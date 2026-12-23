using System.Numerics;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Buffers.Binary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server.Model;

namespace ModForge.Server;

public sealed class BlockInteractionService(DbFactory dbFactory, WorldGen worldGen, InventoryService inventory,
    BlockRegistry registry, Action<int, int, int> invalidateGeometry, ItemDropService? itemDrops = null)
{
    private const float Reach = 5f;
    private readonly object interactionLock = new();
    private FluidSimulation? fluids;
    private Timer? fluidTimer;
    private readonly ConditionalWeakTable<NetworkPlayer, ConcurrentDictionary<(int, int, int), byte>> sentChunks = new();
    private static readonly (int x, int y, int z)[] Faces =
        [(-1, 0, 0), (1, 0, 0), (0, -1, 0), (0, 1, 0), (0, 0, -1), (0, 0, 1)];
    private readonly record struct ChunkBlock(byte X, byte Y, byte Z, string Type, int Health, bool Surface);
    public readonly record struct SnapshotDamage(byte X, byte Y, byte Z, string Type, int Health, bool Surface = true);

    public void StartFlow()
    {
        lock (interactionLock)
        {
            if (fluidTimer != null || registry.FluidTypes.Length == 0) return;
            fluids = new FluidSimulation(dbFactory, registry, IsChunkActive, invalidateGeometry, Broadcast);
            fluidTimer = new Timer(_ =>
            {
                lock (interactionLock)
                {
                    try { fluids?.Tick(); }
                    catch (Exception exception) { Console.Error.WriteLine($"Fluid tick failed: {exception.Message}"); }
                }
            }, null, TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(250));
        }
    }

    public void StopFlow()
    {
        lock (interactionLock)
        {
            fluidTimer?.Dispose();
            fluidTimer = null;
            fluids = null;
        }
    }

    public void ChunkSent(NetworkPlayer player, int x, int y, int z)
    {
        lock (interactionLock)
        {
            bool wasActive = fluids != null && IsChunkActive((x, y, z));
            sentChunks.GetOrCreateValue(player).TryAdd((x, y, z), 1);
            SendChangedBlocks(player, x, y, z);
            if (!wasActive && IsChunkActive((x, y, z))) fluids?.ActivateChunk(x, y, z);
        }
    }

    public void SendChunk(NetworkPlayer player, int x, int y, int z, Func<bool> sendSnapshot)
    {
        lock (interactionLock)
        {
            if (!player.Connected || !sendSnapshot()) return;
            RegisterSentChunk(player, x, y, z, 1);
        }
    }

    public void SendChunks(NetworkPlayer player, Action<Action<int, int, int, IReadOnlyList<SnapshotDamage>, byte>> sendSnapshots)
    {
        lock (interactionLock)
        {
            if (!player.Connected) return;
            sendSnapshots((x, y, z, damaged, cellSize) => RegisterSentChunk(player, x, y, z, cellSize, damaged));
        }
    }

    private void RegisterSentChunk(NetworkPlayer player, int x, int y, int z, byte cellSize,
        IReadOnlyList<SnapshotDamage>? damaged = null)
    {
        bool wasActive = fluids != null && IsChunkActive((x, y, z));
        sentChunks.GetOrCreateValue(player)[(x, y, z)] = cellSize;
        if (cellSize == 1)
        {
            if (damaged == null) SendChangedBlocks(player, x, y, z);
            else
                foreach (var block in damaged)
                    SendChangedBlock(player, x, y, z, block.X, block.Y, block.Z, block.Type, block.Health, block.Surface);
        }
        if (!wasActive && IsChunkActive((x, y, z))) fluids?.ActivateChunk(x, y, z);
    }

    private static void SendChangedBlock(NetworkPlayer player, int x, int y, int z,
        byte bx, byte by, byte bz, string type, int health, bool surface = true)
    {
        if (!BlockInteractionProtocol.IsValidBlockType(type)) return;
        var update = new BlockInteractionUpdate(x * WorldSettings.ChunkSize + bx,
            y * WorldSettings.ChunkSize + by, z * WorldSettings.ChunkSize + bz, type, health, surface);
        player.Stream.SendPacket(new(BlockInteractionProtocol.UpdateCode, BlockInteractionProtocol.WriteUpdate(update)));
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
            .Select(value => new ChunkBlock(value.X, value.Y, value.Z, value.Type, value.Health, value.Surface))
            .ToArray();
        foreach (var block in blocks)
        {
            try { SendChangedBlock(player, x, y, z, block.X, block.Y, block.Z, block.Type, block.Health); }
            catch (IOException) { return; }
            catch (ObjectDisposedException) { return; }
        }
    }

    public void ChunkUnloaded(NetworkPlayer player, int x, int y, int z)
    {
        lock (interactionLock)
            if (sentChunks.TryGetValue(player, out var chunks)) chunks.TryRemove((x, y, z), out _);
    }

    public bool HasSentChunk(NetworkPlayer player, int x, int y, int z) =>
        sentChunks.TryGetValue(player, out var chunks) && chunks.ContainsKey((x, y, z));

    public bool HasSentChunk(NetworkPlayer player, int x, int y, int z, byte cellSize) =>
        sentChunks.TryGetValue(player, out var chunks) && chunks.TryGetValue((x, y, z), out byte current) && current == cellSize;

    public byte SentChunkCellSize(NetworkPlayer player, int x, int y, int z) =>
        sentChunks.TryGetValue(player, out var chunks) && chunks.TryGetValue((x, y, z), out byte cellSize) ? cellSize : (byte)0;

    internal void SendDepthBlock(NetworkPlayer player, int x, int y, int z, SnapshotDamage block)
    {
        if (WasSent(player, (x, y, z)))
            SendChangedBlock(player, x, y, z, block.X, block.Y, block.Z, block.Type, block.Health, false);
    }

    public void RetainChunksInArea(NetworkPlayer player, int x, int y, int z, int radius, bool reset = false)
    {
        lock (interactionLock)
            if (sentChunks.TryGetValue(player, out var chunks))
                foreach (var key in chunks.Keys)
                    if (reset || Math.Abs((long)key.Item1 - x) > radius || Math.Abs((long)key.Item2 - y) > radius ||
                        Math.Abs((long)key.Item3 - z) > radius)
                        chunks.TryRemove(key, out _);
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
        bool predicted = packet.Code == BlockInteractionProtocol.PredictedRequestCode;
        if (packet.Code != BlockInteractionProtocol.RequestCode && !predicted) return false;
        if (packet.Data.Length != BlockInteractionProtocol.RequestSize + (predicted ? 4 : 0)) return true;
        byte[] requestData = predicted ? packet.Data[..BlockInteractionProtocol.RequestSize] : packet.Data;
        if (!BlockInteractionProtocol.TryReadRequest(requestData, out var request)) return true;
        lock (interactionLock)
        {
            PlayerTransformData? transform = null;
            lock (Server.SyncRoot)
            {
                if (player.Player != null && player.Connected && player.HasTransform &&
                    !player.AwaitingCorrection && player.Stats.Get<int>("Health").Value > 0)
                    transform = player.Transform;
            }
            bool responded = false;
            void Confirm(IReadOnlyList<BlockInteractionUpdate> updates)
            {
                var result = BlockInteractionProtocol.WritePredictionResult(
                    BinaryPrimitives.ReadInt32LittleEndian(packet.Data.AsSpan(BlockInteractionProtocol.RequestSize)), updates);
                try { player.Stream.SendPacket(new(BlockInteractionProtocol.PredictionResultCode, result)); }
                catch (IOException exception) { Console.Error.WriteLine($"Block prediction response failed: {exception.Message}"); }
                catch (ObjectDisposedException exception) { Console.Error.WriteLine($"Block prediction response failed: {exception.Message}"); }
                responded = true;
            }
            if (transform != null) Apply(player, request, transform, predicted ? Confirm : null);
            if (predicted && !responded)
            {
                var result = new byte[4];
                BinaryPrimitives.WriteInt32LittleEndian(result,
                    BinaryPrimitives.ReadInt32LittleEndian(packet.Data.AsSpan(BlockInteractionProtocol.RequestSize)));
                try { player.Stream.SendPacket(new(BlockInteractionProtocol.PredictionResultCode, result)); }
                catch (IOException exception) { Console.Error.WriteLine($"Block prediction response failed: {exception.Message}"); }
                catch (ObjectDisposedException exception) { Console.Error.WriteLine($"Block prediction response failed: {exception.Message}"); }
            }
        }
        return true;
    }

    private void Apply(NetworkPlayer player, BlockInteractionRequest request, PlayerTransformData transform,
        Action<IReadOnlyList<BlockInteractionUpdate>>? confirm)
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
        var end = eye + direction * Reach;
        var min = Vector3.Min(eye, end) - new Vector3(1.5f);
        var max = Vector3.Max(eye, end) + new Vector3(1.5f);
        int minX = Math.Min((int)Math.Ceiling(min.X), target.X - 2);
        int minY = Math.Min((int)Math.Ceiling(min.Y), target.Y - 2);
        int minZ = Math.Min((int)Math.Ceiling(min.Z), target.Z - 2);
        int maxX = Math.Max((int)Math.Floor(max.X), target.X + 2);
        int maxY = Math.Max((int)Math.Floor(max.Y), target.Y + 2);
        int maxZ = Math.Max((int)Math.Floor(max.Z), target.Z + 2);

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
            int left = key.Item1 * WorldSettings.ChunkSize;
            int bottom = key.Item2 * WorldSettings.ChunkSize;
            int back = key.Item3 * WorldSettings.ChunkSize;
            IEnumerable<ChunkBlock> source = chunk.Id == 0
                ? chunk.Blocks.Where(block => block.X + left >= minX && block.X + left <= maxX &&
                        block.Y + bottom >= minY && block.Y + bottom <= maxY &&
                        block.Z + back >= minZ && block.Z + back <= maxZ)
                    .Select(block => new ChunkBlock(block.X, block.Y, block.Z, block.Type, block.Health, block.Surface))
                : context.Blocks.AsNoTracking()
                    .Where(block => EF.Property<int?>(block, "ChunkId") == chunk.Id &&
                        block.X >= minX - left && block.X <= maxX - left &&
                        block.Y >= minY - bottom && block.Y <= maxY - bottom &&
                        block.Z >= minZ - back && block.Z <= maxZ - back)
                    .Select(block => new ChunkBlock(block.X, block.Y, block.Z, block.Type, block.Health, block.Surface))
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
        var rayMin = Vector3.Min(eye, end) - new Vector3(0.5f);
        var rayMax = Vector3.Max(eye, end) + new Vector3(0.5f);
        for (int x = (int)Math.Ceiling(rayMin.X); x <= Math.Floor(rayMax.X); x++)
        for (int y = (int)Math.Ceiling(rayMin.Y); y <= Math.Floor(rayMax.Y); y++)
        for (int z = (int)Math.Ceiling(rayMin.Z); z <= Math.Floor(rayMax.Z); z++)
        {
            var center = new Vector3(x, y, z);
            if (Find((x, y, z)) is not { } candidate ||
                registry.TryGetFluid(candidate.Type, out _, out _)) continue;
            var bounds = registry.TryGetBlock(candidate.Type, out var hitDefinition) && hitDefinition.Bounds != null
                ? hitDefinition.Bounds(candidate.Type) : (new Vector3(-0.5f), new Vector3(0.5f));
            if (RayBox(eye, direction, center + bounds.Item1, center + bounds.Item2, nearest,
                    out float distance, out int face) && distance < nearest)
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
        long mineTicks = Stopwatch.GetTimestamp();
        long mineInterval = (long)(Stopwatch.Frequency * 0.15);
        // Permit brief network bunching without increasing the sustained mining rate.
        long mineGrace = (long)(Stopwatch.Frequency * 0.1);
        if (request.Action == BlockInteractionProtocol.Mine && player.LastMineTicks != 0 &&
            mineTicks + mineGrace < player.LastMineTicks + mineInterval) return;
        var updates = new List<BlockInteractionUpdate>();
        var depthUpdates = new List<BlockInteractionUpdate>();
        var newlyExposed = new List<(int x, int y, int z)>();
        var spawnedDrops = new List<(ItemDropStateData state, long created)>();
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
            int maxHealth = registry.TryGetBlock(minedBlock.Type, out var currentDefinition)
                ? currentDefinition.MaxHealth : minedBlock.HealthStat.Value;
            minedBlock.HealthStat.Value = Math.Max(0, Math.Min(minedBlock.HealthStat.Value, maxHealth) - miningDamage);
            if (minedBlock.Health == 0)
            {
                if ((!registry.TryGetFluid(minedBlock.Type, out _, out int fluidLevel) || fluidLevel == 0) &&
                    registry.TryGetBlock(minedBlock.Type, out var definition) && itemDrops != null)
                {
                    var loot = definition.Loot?.Invoke(Random.Shared) ?? [new InventorySlot(definition.ItemId, 1)];
                    spawnedDrops = itemDrops.Insert(context.Database.GetDbConnection(), transaction.GetDbTransaction(),
                        new Vector3(target.Item1, target.Item2, target.Item3), loot.Take(64));
                }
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
                    if (!neighborData.Value.Surface) newlyExposed.Add(position);
                    neighbor.Surface = true;
                    updates.Add(new(position.Item1, position.Item2, position.Item3, neighbor.Type, neighbor.Health));
                }
                var seen = updates.Select(update => (update.X, update.Y, update.Z)).ToHashSet();
                foreach (var exposed in newlyExposed)
                foreach (var face in Faces)
                {
                    var position = (exposed.x + face.x, exposed.y + face.y, exposed.z + face.z);
                    if (!seen.Add(position) ||
                        Math.Abs((long)position.Item1) > BlockInteractionProtocol.MaxCoordinate ||
                        Math.Abs((long)position.Item2) > BlockInteractionProtocol.MaxCoordinate ||
                        Math.Abs((long)position.Item3) > BlockInteractionProtocol.MaxCoordinate) continue;
                    var block = Find(position);
                    if (block is not { Surface: false, Health: > 0 } ||
                        !BlockInteractionProtocol.IsValidBlockType(block.Value.Type)) continue;
                    depthUpdates.Add(new(position.Item1, position.Item2, position.Item3, block.Value.Type, block.Value.Health, false));
                }
            }
            else updates.Add(new(target.Item1, target.Item2, target.Item3, minedBlock.Type, minedBlock.Health, minedBlock.Surface));
        }
        else
        {
            var face = Faces[request.Face];
            var position = (target.Item1 + face.x, target.Item2 + face.y, target.Item3 + face.z);
            if (Math.Abs((long)position.Item1) > BlockInteractionProtocol.MaxCoordinate ||
                Math.Abs((long)position.Item2) > BlockInteractionProtocol.MaxCoordinate ||
                Math.Abs((long)position.Item3) > BlockInteractionProtocol.MaxCoordinate) return;
            var key = ChunkOf(position);
            var existing = Find(position);
            if (!WasSent(player, key) || GetChunk(key).Id == 0 ||
                (existing.HasValue && !registry.TryGetFluid(existing.Value.Type, out _, out _)) ||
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
            string? placedType = definition.PlacementTypes == null ? definition.BlockType :
                definition.PlacementTypes[request.Face];
            if (placedType == null || (definition.PlacementTypes != null && !registry.IsSolid(targetData.Value.Type))) return;
            command.Parameters.Clear();
            command.CommandText = count == 1
                ? "DELETE FROM InventorySlots WHERE PlayerId = @player AND Slot = @slot AND ItemId = @item AND Count = @count"
                : "UPDATE InventorySlots SET Count = Count - 1 WHERE PlayerId = @player AND Slot = @slot AND ItemId = @item AND Count = @count";
            Add(command, "@player", player.Player.Id);
            Add(command, "@slot", request.Slot);
            Add(command, "@item", itemId);
            Add(command, "@count", count);
            if (command.ExecuteNonQuery() != 1) return;
            if (existing.HasValue)
            {
                var replaced = FindTracked(position);
                if (replaced == null) throw new InvalidOperationException("Fluid to replace was not found.");
                context.Blocks.Remove(replaced);
            }
            var local = Local(position, key);
            var block = new Block { X = (byte)local.Item1, Y = (byte)local.Item2, Z = (byte)local.Item3,
                Type = placedType, Health = definition.MaxHealth, Opaque = definition.Opaque, Surface = true };
            context.Blocks.Add(block);
            context.Entry(block).Property("ChunkId").CurrentValue = GetChunk(key).Id;
            updates.Add(new(position.Item1, position.Item2, position.Item3, placedType, definition.MaxHealth));
            var belowPosition = (position.Item1, position.Item2 - 1, position.Item3);
            var belowData = Find(belowPosition);
            if (belowData.HasValue && registry.TryGetBlock(belowData.Value.Type, out var belowDefinition) &&
                belowDefinition.CoveredReplacementType is { } replacementType)
            {
                if (!registry.TryGetBlock(replacementType, out var replacement))
                    throw new InvalidOperationException($"Unknown covered block replacement {replacementType}.");
                var belowChunk = GetChunk(ChunkOf(belowPosition));
                if (belowChunk.Id == 0 && context.Entry(belowChunk).State == EntityState.Detached)
                    context.Chunks.Add(belowChunk);
                var below = FindTracked(belowPosition) ??
                    throw new InvalidOperationException("Covered block was not found.");
                below.Type = replacement.BlockType;
                below.Health = replacement.MaxHealth;
                below.Opaque = replacement.Opaque;
                updates.Add(new(belowPosition.Item1, belowPosition.Item2, belowPosition.Item3, below.Type, below.Health, below.Surface));
            }
        }
        context.SaveChanges();
        transaction.Commit();
        if (spawnedDrops.Count > 0) itemDrops!.Publish(spawnedDrops);
        if (request.Action == BlockInteractionProtocol.Mine)
            player.LastMineTicks = player.LastMineTicks == 0 ? mineTicks :
                Math.Max(mineTicks, player.LastMineTicks + mineInterval);
        if (request.Action == BlockInteractionProtocol.Place || updates[0].Health == 0)
        {
            foreach (var changed in (request.Action == BlockInteractionProtocol.Place ? updates : updates.Take(1))
                         .Select(update => ChunkOf((update.X, update.Y, update.Z))).Distinct())
                invalidateGeometry(changed.Item1, changed.Item2, changed.Item3);
        }
        if (confirm != null)
            confirm(updates.Where((update, index) => index == 0 ||
                WasSent(player, ChunkOf((update.X, update.Y, update.Z)))).ToArray());
        for (int i = 0; i < updates.Count; i++)
        {
            var update = updates[i];
            var key = ChunkOf((update.X, update.Y, update.Z));
            Broadcast(key, update, confirm != null ? player : null);
        }
        foreach (var update in depthUpdates)
        {
            var key = ChunkOf((update.X, update.Y, update.Z));
            if (confirm != null && WasSent(player, key))
            {
                try { player.Stream.SendPacket(new(BlockInteractionProtocol.UpdateCode, BlockInteractionProtocol.WriteUpdate(update))); }
                catch (IOException exception) { Console.Error.WriteLine($"Block depth update failed: {exception.Message}"); }
                catch (ObjectDisposedException exception) { Console.Error.WriteLine($"Block depth update failed: {exception.Message}"); }
            }
            Broadcast(key, update, confirm != null ? player : null);
        }
        if (fluids != null && (request.Action == BlockInteractionProtocol.Place || updates[0].Health == 0))
        {
            var changedPosition = (updates[0].X, updates[0].Y, updates[0].Z);
            bool IsFluidAt((int x, int y, int z) position) =>
                Find(position) is { } block && registry.TryGetFluid(block.Type, out _, out _);
            bool nearFluid = registry.TryGetFluid(updates[0].Type, out _, out _) || IsFluidAt(changedPosition) ||
                Faces.Any(face => IsFluidAt((changedPosition.X + face.x, changedPosition.Y + face.y, changedPosition.Z + face.z))) ||
                Faces.Where(face => face.y == 0).Any(face =>
                    IsFluidAt((changedPosition.X + face.x, changedPosition.Y + 1, changedPosition.Z + face.z)));
            fluids.BlockChanged(changedPosition, nearFluid);
        }
        if (request.Action == BlockInteractionProtocol.Place || wornTool != null)
            inventory.SendInitial(player);
    }

    private bool WasSent(NetworkPlayer player, (int, int, int) key) =>
        sentChunks.TryGetValue(player, out var chunks) && chunks.TryGetValue(key, out byte cellSize) && cellSize == 1;

    private bool IsChunkActive((int, int, int) key) =>
        Server.Players.Keys.Any(player => player.Connected && WasSent(player, key));

    private void Broadcast((int, int, int) key, BlockInteractionUpdate update) => Broadcast(key, update, null);

    private void Broadcast((int, int, int) key, BlockInteractionUpdate update, NetworkPlayer? excluded)
    {
        var packet = new NetworkPacket(BlockInteractionProtocol.UpdateCode, BlockInteractionProtocol.WriteUpdate(update));
        foreach (var player in Server.Players.Keys)
        {
            if (player == excluded || !player.Connected || !WasSent(player, key)) continue;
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