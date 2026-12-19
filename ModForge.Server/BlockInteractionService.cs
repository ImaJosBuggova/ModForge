using System.Numerics;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server.Model;

namespace ModForge.Server;

public sealed class BlockInteractionService(DbFactory dbFactory, WorldGen worldGen, InventoryService inventory,
    BlockRegistry registry, Action<int, int, int> invalidateGeometry)
{
    private const float Reach = 5f;
    private readonly object interactionLock = new();
    private readonly ConditionalWeakTable<NetworkPlayer, ConcurrentDictionary<(int, int, int), byte>> sentChunks = new();
    private static readonly (int x, int y, int z)[] Faces =
        [(-1, 0, 0), (1, 0, 0), (0, -1, 0), (0, 1, 0), (0, 0, -1), (0, 0, 1)];
    private readonly record struct ChunkBlock(byte X, byte Y, byte Z, string Type, int Health);

    public void ChunkSent(NetworkPlayer player, int x, int y, int z)
    {
        lock (interactionLock)
        {
            sentChunks.GetOrCreateValue(player).TryAdd((x, y, z), 0);
            SendChangedBlocks(player, x, y, z);
        }
    }

    public void SendChunk(NetworkPlayer player, int x, int y, int z, Func<bool> sendSnapshot)
    {
        lock (interactionLock)
        {
            if (!player.Connected || !sendSnapshot()) return;
            sentChunks.GetOrCreateValue(player).TryAdd((x, y, z), 0);
            SendChangedBlocks(player, x, y, z);
        }
    }

    private void SendChangedBlocks(NetworkPlayer player, int x, int y, int z)
    {
        using var context = dbFactory.CreateDbContext();
        int chunkId = context.Chunks.AsNoTracking()
            .Where(value => value.X == x && value.Y == y && value.Z == z)
            .Select(value => value.Id)
            .FirstOrDefault();
        if (chunkId == 0) return;
        var blocks = context.Blocks.AsNoTracking()
            .Where(value => EF.Property<int?>(value, "ChunkId") == chunkId &&
                value.Surface && value.Health != 20 && value.Health > 0)
            .Select(value => new ChunkBlock(value.X, value.Y, value.Z, value.Type, value.Health))
            .ToArray();
        foreach (var block in blocks)
        {
            if (!BlockInteractionProtocol.IsValidBlockType(block.Type)) continue;
            var update = new BlockInteractionUpdate(x * WorldSettings.ChunkSize + block.X,
                y * WorldSettings.ChunkSize + block.Y, z * WorldSettings.ChunkSize + block.Z, block.Type, block.Health);
            try { player.Stream.SendPacket(new(BlockInteractionProtocol.UpdateCode, BlockInteractionProtocol.WriteUpdate(update))); }
            catch (IOException) { return; }
            catch (ObjectDisposedException) { return; }
        }
    }

    public void ChunkUnloaded(NetworkPlayer player, int x, int y, int z)
    {
        if (sentChunks.TryGetValue(player, out var chunks)) chunks.TryRemove((x, y, z), out _);
    }

    public bool HandlePacket(NetworkPlayer player, NetworkPacket packet)
    {
        if (packet.Code == BlockInteractionProtocol.UnloadCode)
        {
            if (packet.Data.Length == 12)
            {
                var chunk = packet.AsType<ChunkRequestData>();
                ChunkUnloaded(player, chunk.X, chunk.Y, chunk.Z);
            }
            return true;
        }
        if (packet.Code != BlockInteractionProtocol.RequestCode) return false;
        if (packet.Data.Length != BlockInteractionProtocol.RequestSize ||
            !BlockInteractionProtocol.TryReadRequest(packet.Data, out var request)) return true;
        lock (interactionLock)
        {
            PlayerTransformData transform;
            lock (Server.SyncRoot)
            {
                if (invalidateGeometry == null || player.Player == null || !player.Connected || !player.HasTransform ||
                    player.AwaitingCorrection || player.Stats.Get<int>("Health").Value <= 0) return true;
                transform = player.Transform;
            }
            Apply(player, request, transform);
        }
        return true;
    }

    private void Apply(NetworkPlayer player, BlockInteractionRequest request, PlayerTransformData transform)
    {
        if (!float.IsFinite(transform.PositionX) || !float.IsFinite(transform.PositionY) ||
            !float.IsFinite(transform.PositionZ) || !float.IsFinite(transform.RotationX) ||
            !float.IsFinite(transform.RotationY)) return;
        var eye = new Vector3(transform.PositionX, transform.PositionY + 1.8f, transform.PositionZ);
        var direction = new Vector3(-MathF.Sin(transform.RotationY) * MathF.Cos(transform.RotationX),
            MathF.Sin(transform.RotationX), -MathF.Cos(transform.RotationY) * MathF.Cos(transform.RotationX));
        var target = (request.X, request.Y, request.Z);
        var targetChunk = ChunkOf(target);
        if (!WasSent(player, targetChunk)) return;

        using var context = dbFactory.CreateDbContext();
        var chunks = new Dictionary<(int, int, int), Chunk>();
        var blockIndexes = new Dictionary<(int, int, int), Dictionary<(int, int, int), ChunkBlock>>();
        Chunk GetChunk((int, int, int) key)
        {
            if (chunks.TryGetValue(key, out var existing)) return existing;
            var chunk = context.Chunks
                .FirstOrDefault(value => value.X == key.Item1 && value.Y == key.Item2 && value.Z == key.Item3);
            chunk ??= new Chunk { X = key.Item1, Y = key.Item2, Z = key.Item3,
                Blocks = worldGen.GenerateChunkBlocks(key.Item1, key.Item2, key.Item3) };
            chunks.Add(key, chunk);
            return chunk;
        }
        Dictionary<(int, int, int), ChunkBlock> GetBlockIndex((int, int, int) key)
        {
            if (blockIndexes.TryGetValue(key, out var existing)) return existing;
            var chunk = GetChunk(key);
            IEnumerable<ChunkBlock> source = chunk.Id == 0
                ? chunk.Blocks.Select(block => new ChunkBlock(block.X, block.Y, block.Z, block.Type, block.Health))
                : context.Blocks.AsNoTracking()
                    .Where(block => EF.Property<int?>(block, "ChunkId") == chunk.Id)
                    .Select(block => new ChunkBlock(block.X, block.Y, block.Z, block.Type, block.Health))
                    .AsEnumerable();
            var index = new Dictionary<(int, int, int), ChunkBlock>();
            foreach (var block in source)
                index.TryAdd((block.X, block.Y, block.Z), block);
            blockIndexes.Add(key, index);
            return index;
        }
        ChunkBlock? Find((int, int, int) position)
        {
            var key = ChunkOf(position);
            var local = Local(position, key);
            return GetBlockIndex(key).TryGetValue(local, out var found) ? found : null;
        }
        Block? FindTracked((int, int, int) position)
        {
            var key = ChunkOf(position);
            var local = Local(position, key);
            var chunk = GetChunk(key);
            if (chunk.Id == 0)
                return chunk.Blocks.FirstOrDefault(block =>
                    block.X == local.Item1 && block.Y == local.Item2 && block.Z == local.Item3);
            return context.Blocks.FirstOrDefault(block => EF.Property<int?>(block, "ChunkId") == chunk.Id &&
                block.X == local.Item1 && block.Y == local.Item2 && block.Z == local.Item3);
        }

        float nearest = Reach;
        (int, int, int)? hit = null;
        int hitFace = -1;
        var end = eye + direction * Reach;
        var min = Vector3.Min(eye, end) - new Vector3(0.5f);
        var max = Vector3.Max(eye, end) + new Vector3(0.5f);
        for (int x = (int)Math.Ceiling(min.X); x <= Math.Floor(max.X); x++)
        for (int y = (int)Math.Ceiling(min.Y); y <= Math.Floor(max.Y); y++)
        for (int z = (int)Math.Ceiling(min.Z); z <= Math.Floor(max.Z); z++)
        {
            var center = new Vector3(x, y, z);
            if (RayBox(eye, direction, center - new Vector3(0.5f), center + new Vector3(0.5f), nearest,
                    out float distance, out int face) && Find((x, y, z)).HasValue && distance < nearest)
            {
                nearest = distance;
                hit = (x, y, z);
                hitFace = face;
            }
        }
        if (hit != target || hitFace != request.Face) return;
        var playerPositions = PlayerPositions(context);
        if (PlayerInRay(playerPositions, player.Player!.Id, eye, direction, nearest)) return;

        var targetData = Find(target);
        if (!targetData.HasValue || targetData.Value.Health <= 0 ||
            !BlockInteractionProtocol.IsValidBlockType(targetData.Value.Type) ||
            GetChunk(targetChunk).Id == 0) return;
        var targetBlock = request.Action == BlockInteractionProtocol.Mine ? FindTracked(target) : null;
        if (request.Action == BlockInteractionProtocol.Mine && targetBlock == null) return;
        if (request.Action == BlockInteractionProtocol.Mine && player.LastMineTicks != 0 &&
            Stopwatch.GetElapsedTime(player.LastMineTicks).TotalSeconds < 0.15) return;
        var updates = new List<BlockInteractionUpdate>();
        string? droppedItem = null;
        int miningDamage = 1;
        InventorySlot? wornTool = null;
        if (request.Action == BlockInteractionProtocol.Mine && request.Slot < 10)
        {
            var held = inventory.GetSlot(player, request.Slot);
            if (held != null && registry.TryGetMiningTool(held.ItemId, out var tool) &&
                (tool.MaxDurability == 0 || (held.Count == 1 && held.Durability is > 0 &&
                    held.Durability <= tool.MaxDurability)))
            {
                if (tool.MaxDurability > 0) wornTool = held;
                if (registry.TryGetBlock(targetData.Value.Type, out var minedDefinition) &&
                    minedDefinition.MiningCategory == tool.MiningCategory)
                    miningDamage = tool.MiningDamage;
            }
        }
        using var transaction = context.Database.BeginTransaction();
        if (request.Action == BlockInteractionProtocol.Mine)
        {
            var minedBlock = targetBlock;
            if (minedBlock == null) return;
            if (wornTool != null)
            {
                using var command = context.Database.GetDbConnection().CreateCommand();
                command.Transaction = transaction.GetDbTransaction();
                command.CommandText = wornTool.Durability == 1
                    ? "DELETE FROM InventorySlots WHERE PlayerId = @player AND Slot = @slot AND ItemId = @item AND Count = 1 AND Durability = @durability"
                    : "UPDATE InventorySlots SET Durability = Durability - 1 WHERE PlayerId = @player AND Slot = @slot AND ItemId = @item AND Count = 1 AND Durability = @durability";
                Add(command, "@player", player.Player!.Id);
                Add(command, "@slot", request.Slot);
                Add(command, "@item", wornTool.ItemId);
                Add(command, "@durability", wornTool.Durability!.Value);
                if (command.ExecuteNonQuery() != 1) return;
            }
            player.LastMineTicks = Stopwatch.GetTimestamp();
            minedBlock.HealthStat.Value = Math.Max(0, minedBlock.HealthStat.Value - miningDamage);
            if (minedBlock.Health == 0)
            {
                if (registry.TryGetBlock(minedBlock.Type, out var definition)) droppedItem = definition.ItemId;
                context.Blocks.Remove(minedBlock);
                updates.Add(new(target.Item1, target.Item2, target.Item3, "", 0));
                foreach (var face in Faces)
                {
                    var position = (target.Item1 + face.x, target.Item2 + face.y, target.Item3 + face.z);
                    if (Math.Abs((long)position.Item1) > BlockInteractionProtocol.MaxCoordinate ||
                        Math.Abs((long)position.Item2) > BlockInteractionProtocol.MaxCoordinate ||
                        Math.Abs((long)position.Item3) > BlockInteractionProtocol.MaxCoordinate) continue;
                    var neighborData = Find(position);
                    if (!neighborData.HasValue || neighborData.Value.Health <= 0 ||
                        !BlockInteractionProtocol.IsValidBlockType(neighborData.Value.Type)) continue;
                    var neighborKey = ChunkOf(position);
                    var neighborChunk = GetChunk(neighborKey);
                    if (neighborChunk.Id == 0 && context.Entry(neighborChunk).State == EntityState.Detached)
                        context.Chunks.Add(neighborChunk);
                    var neighbor = FindTracked(position);
                    if (neighbor == null) continue;
                    neighbor.Surface = true;
                    updates.Add(new(position.Item1, position.Item2, position.Item3, neighbor.Type, neighbor.Health));
                }
            }
            else updates.Add(new(target.Item1, target.Item2, target.Item3, minedBlock.Type, minedBlock.Health));
        }
        else
        {
            var face = Faces[request.Face];
            var position = (target.Item1 + face.x, target.Item2 + face.y, target.Item3 + face.z);
            if (Math.Abs((long)position.Item1) > BlockInteractionProtocol.MaxCoordinate ||
                Math.Abs((long)position.Item2) > BlockInteractionProtocol.MaxCoordinate ||
                Math.Abs((long)position.Item3) > BlockInteractionProtocol.MaxCoordinate) return;
            var key = ChunkOf(position);
            if (!WasSent(player, key) || GetChunk(key).Id == 0 || Find(position).HasValue ||
                PlayerOverlaps(playerPositions, position)) return;
            var connection = context.Database.GetDbConnection();
            using var command = connection.CreateCommand();
            command.Transaction = context.Database.CurrentTransaction!.GetDbTransaction();
            command.CommandText = "SELECT ItemId, Count FROM InventorySlots WHERE PlayerId = @player AND Slot = @slot";
            Add(command, "@player", player.Player!.Id);
            Add(command, "@slot", request.Slot);
            string itemId;
            int count;
            using (var reader = command.ExecuteReader())
            {
                if (!reader.Read()) return;
                itemId = reader.GetString(0);
                count = reader.GetInt32(1);
            }
            if (count < 1 || !registry.TryGet(itemId, out var definition)) return;
            command.Parameters.Clear();
            command.CommandText = count == 1
                ? "DELETE FROM InventorySlots WHERE PlayerId = @player AND Slot = @slot AND ItemId = @item AND Count = @count"
                : "UPDATE InventorySlots SET Count = Count - 1 WHERE PlayerId = @player AND Slot = @slot AND ItemId = @item AND Count = @count";
            Add(command, "@player", player.Player.Id);
            Add(command, "@slot", request.Slot);
            Add(command, "@item", itemId);
            Add(command, "@count", count);
            if (command.ExecuteNonQuery() != 1) return;
            var local = Local(position, key);
            var block = new Block { X = (byte)local.Item1, Y = (byte)local.Item2, Z = (byte)local.Item3,
                Type = definition.BlockType, Health = definition.MaxHealth, Opaque = definition.Opaque, Surface = true };
            context.Blocks.Add(block);
            context.Entry(block).Property("ChunkId").CurrentValue = GetChunk(key).Id;
            updates.Add(new(position.Item1, position.Item2, position.Item3, definition.BlockType, definition.MaxHealth));
        }
        context.SaveChanges();
        transaction.Commit();
        bool collected = request.Action != BlockInteractionProtocol.Mine || droppedItem == null ||
            inventory.Give(player.Player!.Username, new InventorySlot(droppedItem, 1), notifyOnline: false);
        foreach (var update in updates)
        {
            var key = ChunkOf((update.X, update.Y, update.Z));
            invalidateGeometry(key.Item1, key.Item2, key.Item3);
            Broadcast(key, update);
        }
        if (request.Action == BlockInteractionProtocol.Place || wornTool != null ||
            (request.Action == BlockInteractionProtocol.Mine && droppedItem != null && collected))
            inventory.SendInitial(player);
        if (!collected)
            player.Stream.SendPacket(new(ChatProtocol.ServerMessage, System.Text.Encoding.UTF8.GetBytes("Inventory full; block was not collected.")));
    }

    private bool WasSent(NetworkPlayer player, (int, int, int) key) =>
        sentChunks.TryGetValue(player, out var chunks) && chunks.ContainsKey(key);

    private void Broadcast((int, int, int) key, BlockInteractionUpdate update)
    {
        var packet = new NetworkPacket(BlockInteractionProtocol.UpdateCode, BlockInteractionProtocol.WriteUpdate(update));
        foreach (var player in Server.Players.Keys)
        {
            if (!player.Connected || !WasSent(player, key)) continue;
            try { player.Stream.SendPacket(packet); }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
        }
    }

    private static bool PlayerInRay(IReadOnlyList<(int id, Vector3 feet)> positions, int sourceId,
        Vector3 eye, Vector3 direction, float distance)
    {
        foreach (var entry in positions)
            if (entry.id != sourceId && RayBox(eye, direction,
                entry.feet + new Vector3(-0.3f, 0, -0.3f), entry.feet + new Vector3(0.3f, 1.9f, 0.3f),
                distance, out _, out _)) return true;
        return false;
    }

    private static bool PlayerOverlaps(IReadOnlyList<(int id, Vector3 feet)> positions, (int, int, int) block)
    {
        var center = new Vector3(block.Item1, block.Item2, block.Item3);
        foreach (var entry in positions)
            if (Math.Abs(entry.feet.X - center.X) < 0.8f && Math.Abs(entry.feet.Z - center.Z) < 0.8f &&
                entry.feet.Y < center.Y + 0.5f && entry.feet.Y + 1.9f > center.Y - 0.5f) return true;
        return false;
    }

    private static (int id, Vector3 feet)[] PlayerPositions(GameContext context)
    {
        (int id, Vector3 feet)[] online;
        lock (Server.SyncRoot)
            online = Server.Players.Keys
                .Where(player => player.Connected && player.Player != null && player.HasTransform)
                .Select(player => (player.Player!.Id,
                    new Vector3(player.Transform.PositionX, player.Transform.PositionY, player.Transform.PositionZ)))
                .ToArray();
        var onlineIds = online.Select(player => player.id).ToHashSet();
        var positions = new List<(int id, Vector3 feet)>(online);
        foreach (var player in context.Players.AsNoTracking().Where(player => player.Health > 0))
            if (!onlineIds.Contains(player.Id) && double.IsFinite(player.PositionX) && double.IsFinite(player.PositionY) && double.IsFinite(player.PositionZ))
                positions.Add((player.Id, new Vector3((float)player.PositionX, (float)player.PositionY, (float)player.PositionZ)));
        return positions.ToArray();
    }

    private static bool RayBox(Vector3 origin, Vector3 direction, Vector3 min, Vector3 max, float range,
        out float distance, out int face)
    {
        float near = 0, far = range;
        face = -1;
        for (int axis = 0; axis < 3; axis++)
        {
            float value = origin[axis], delta = direction[axis];
            if (Math.Abs(delta) < 0.000001f)
            {
                if (value < min[axis] || value > max[axis]) { distance = 0; return false; }
                continue;
            }
            float first = (min[axis] - value) / delta, second = (max[axis] - value) / delta;
            float entry = Math.Min(first, second);
            if (entry > near) { near = entry; face = axis * 2 + (first > second ? 1 : 0); }
            far = Math.Min(far, Math.Max(first, second));
            if (near > far) { distance = 0; return false; }
        }
        distance = near;
        return true;
    }

    private static (int, int, int) ChunkOf((int, int, int) value) =>
        ((int)Math.Floor((double)value.Item1 / WorldSettings.ChunkSize),
         (int)Math.Floor((double)value.Item2 / WorldSettings.ChunkSize),
         (int)Math.Floor((double)value.Item3 / WorldSettings.ChunkSize));

    private static (int, int, int) Local((int, int, int) value, (int, int, int) chunk) =>
        (value.Item1 - chunk.Item1 * WorldSettings.ChunkSize, value.Item2 - chunk.Item2 * WorldSettings.ChunkSize,
         value.Item3 - chunk.Item3 * WorldSettings.ChunkSize);

    private static void Add(System.Data.Common.DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}