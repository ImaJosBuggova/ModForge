using System.Threading.Channels;
using System.Runtime.CompilerServices;
using System.Buffers.Binary;
using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server.Model;

namespace ModForge.Server;

public sealed class ChunkRequestService
{
    private const int QueueCapacity = 512;
    private readonly DbFactory dbFactory;
    private readonly WorldGen worldGen;
    private readonly BlockInteractionService blockInteractions;
    private readonly BlockRegistry blockRegistry;
    private readonly Channel<Request> requests = Channel.CreateBounded<Request>(new BoundedChannelOptions(QueueCapacity)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = false,
        SingleWriter = false
    });
    private readonly object[] chunkLocks = Enumerable.Range(0, 256).Select(_ => new object()).ToArray();
    private readonly Task[] workers;
    private readonly ConditionalWeakTable<NetworkPlayer, AreaState> areas = new();

    private readonly record struct ChunkKey(int X, int Y, int Z);
    private static readonly (int x, int y, int z)[] Faces =
        [(-1, 0, 0), (1, 0, 0), (0, -1, 0), (0, 1, 0), (0, 0, -1), (0, 0, 1)];
    private readonly record struct Request(NetworkPlayer Player, ChunkKey[] Chunks, bool Bulk,
        AreaState? Area = null, int Revision = 0, int Id = 0, int Radius = 0, ChunkKey Center = default,
        (float x, float y, float z) Forward = default);
    private readonly record struct SurfaceBlock(byte X, byte Y, byte Z, string Type, int Health, bool Surface);
    private sealed class AreaState { public int Revision; }

    public ChunkRequestService(DbFactory dbFactory, WorldGen worldGen, BlockInteractionService blockInteractions, BlockRegistry blockRegistry)
    {
        this.dbFactory = dbFactory;
        this.worldGen = worldGen;
        this.blockInteractions = blockInteractions;
        this.blockRegistry = blockRegistry;
        int workerCount = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
        workers = Enumerable.Range(0, workerCount).Select(_ => Task.Run(ProcessRequests)).ToArray();
    }

    public bool TryQueue(NetworkPlayer player, ChunkRequestData chunk)
    {
        var key = new ChunkKey(chunk.X, chunk.Y, chunk.Z);
        if (!InRange(player, key)) return false;

        if (requests.Writer.TryWrite(new Request(player, [key], false))) return true;

        Console.Error.WriteLine($"Chunk request queue is full; deferred chunk ({key.X}, {key.Y}, {key.Z}) for player {player.Id}.");
        return false;
    }

    public bool TryQueueBatch(NetworkPlayer player, IReadOnlyList<ChunkRequestData> chunks)
    {
        if (chunks.Count is < 1 or > ChunkBatchProtocol.MaxChunks) return false;
        var keys = chunks.Select(chunk => new ChunkKey(chunk.X, chunk.Y, chunk.Z))
            .Distinct().Where(key => InRange(player, key)).ToArray();
        if (keys.Length == 0) return false;
        if (requests.Writer.TryWrite(new Request(player, keys, true))) return true;
        Console.Error.WriteLine($"Chunk request queue is full; deferred batch for player {player.Id}.");
        return false;
    }

    public void QueueArea(NetworkPlayer player, int id, int x, int y, int z, int radius, int? retainRadius = null,
        bool resetSubscriptions = false, (float x, float y, float z) forward = default)
    {
        var state = areas.GetOrCreateValue(player);
        int revision = Interlocked.Increment(ref state.Revision);
        if (radius < WorldSettings.MinProtocolDistance || radius > WorldSettings.MaxRenderDistance ||
            (retainRadius ?? radius) < radius || (retainRadius ?? radius) > WorldSettings.MaxRenderDistance ||
            !InRange(player, new ChunkKey(x, y, z)))
        {
            SendAreaComplete(player, id, false);
            return;
        }
        blockInteractions.RetainChunksInArea(player, x, y, z, retainRadius ?? radius, resetSubscriptions);
        if (!requests.Writer.TryWrite(new Request(player, [new ChunkKey(x, y, z)], true, state, revision, id, radius,
            Forward: forward)))
        {
            Console.Error.WriteLine($"Chunk request queue is full; deferred area for player {player.Id}.");
            SendAreaComplete(player, id, false);
        }
    }

    private static void SendAreaComplete(NetworkPlayer player, int id, bool success)
    {
        player.Stream.SendPacket(new NetworkPacket(ChunkBatchProtocol.AreaCode, ChunkBatchProtocol.WriteAreaResult(id, success)));
    }

    private async Task ProcessRequests()
    {
        await foreach (var request in requests.Reader.ReadAllAsync())
        {
            bool success = false;
            try
            {
                if (request.Area == null) Process(request);
                else
                {
                    if (Volatile.Read(ref request.Area.Revision) != request.Revision) continue;
                    var center = request.Chunks[0];
                    var keys = new List<ChunkKey>();
                    for (int dx = -request.Radius; dx <= request.Radius; dx++)
                    for (int dz = -request.Radius; dz <= request.Radius; dz++)
                    for (int dy = -request.Radius; dy <= request.Radius; dy++)
                    {
                        if (ChunkView.IsVisible((center.X + dx, center.Y + dy, center.Z + dz),
                                (center.X, center.Y, center.Z), request.Forward))
                            keys.Add(new ChunkKey(center.X + dx, center.Y + dy, center.Z + dz));
                    }
                    keys.Sort((a, b) =>
                    {
                        long Distance(ChunkKey c) => (long)(c.X - center.X) * (c.X - center.X) +
                            (long)(c.Y - center.Y) * (c.Y - center.Y) + (long)(c.Z - center.Z) * (c.Z - center.Z);
                        return Distance(a).CompareTo(Distance(b));
                    });
                    var progress = Stopwatch.StartNew();
                    void SendProgressIfDue()
                    {
                        if (progress.Elapsed < TimeSpan.FromSeconds(5)) return;
                        var data = new byte[sizeof(int)];
                        BinaryPrimitives.WriteInt32LittleEndian(data, request.Id);
                        request.Player.Stream.SendPacket(new NetworkPacket(ChunkBatchProtocol.AreaProgressCode, data));
                        progress.Restart();
                    }
                    success = true;
                    for (int i = 0; i < keys.Count && request.Player.Connected &&
                         Volatile.Read(ref request.Area.Revision) == request.Revision;)
                    {
                        int count = i == 0 ? 1 : Math.Min(ChunkBatchProtocol.AreaGroupSize, keys.Count - i);
                        var group = keys.Skip(i).Take(count)
                            .Where(key =>
                            {
                                int distance = Math.Max(Math.Abs(key.X - center.X),
                                    Math.Max(Math.Abs(key.Y - center.Y), Math.Abs(key.Z - center.Z)));
                                byte current = blockInteractions.SentChunkCellSize(request.Player, key.X, key.Y, key.Z);
                                byte desired = ChunkView.LodCellSizeWithHysteresis(distance,
                                    request.Player.RenderDistance, current);
                                return !blockInteractions.HasSentChunk(request.Player, key.X, key.Y, key.Z, desired);
                            }).ToArray();
                        if (group.Length > 0 && !Process(new Request(request.Player, group, true, request.Area,
                            request.Revision, Center: center)))
                            success = false;
                        SendProgressIfDue();
                        i += count;
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException or
                DbUpdateException or SqliteException or InvalidOperationException or ArgumentException or
                NotSupportedException)
            {
                success = false;
                Console.Error.WriteLine($"Failed to load chunk batch for player {request.Player.Id}: {exception.Message}");
            }
            finally
            {
                if (request.Area != null && request.Player.Connected &&
                    Volatile.Read(ref request.Area.Revision) == request.Revision)
                {
                    try { SendAreaComplete(request.Player, request.Id, success); }
                    catch (IOException exception) { Console.Error.WriteLine($"Chunk completion failed: {exception.Message}"); }
                    catch (ObjectDisposedException exception) { Console.Error.WriteLine($"Chunk completion failed: {exception.Message}"); }
                }
            }
        }
    }

    private bool Process(Request request)
    {
        bool complete = true;
        using var context = dbFactory.CreateDbContext();
        var prepared = new List<(ChunkKey chunk, int id)>(request.Chunks.Length);
        var xs = request.Chunks.Select(key => key.X).Distinct().ToArray();
        var ys = request.Chunks.Select(key => key.Y).Distinct().ToArray();
        var zs = request.Chunks.Select(key => key.Z).Distinct().ToArray();
        var storedIds = new Dictionary<ChunkKey, int>();
        foreach (var value in context.Chunks.AsNoTracking()
            .Where(value => xs.Contains(value.X) && ys.Contains(value.Y) && zs.Contains(value.Z))
            .Select(value => new { value.X, value.Y, value.Z, value.Id })
            .AsEnumerable())
            storedIds.TryAdd(new ChunkKey(value.X, value.Y, value.Z), value.Id);
        foreach (var chunk in request.Chunks)
        {
            if (request.Area != null && Volatile.Read(ref request.Area.Revision) != request.Revision) return false;
            if (!InRange(request, chunk)) { complete = false; continue; }
            if (storedIds.TryGetValue(chunk, out int existingId))
            {
                prepared.Add((chunk, existingId));
                continue;
            }
            lock (chunkLocks[(int)((uint)chunk.GetHashCode() % (uint)chunkLocks.Length)])
            {
                if (!InRange(request, chunk)) { complete = false; continue; }
                var storedChunk = context.Chunks.AsNoTracking().FirstOrDefault(value =>
                    value.X == chunk.X && value.Y == chunk.Y && value.Z == chunk.Z);
                if (storedChunk == null)
                {
                    int id = StoreGeneratedChunk(context, chunk,
                        worldGen.GenerateChunkBlocks(chunk.X, chunk.Y, chunk.Z));
                    prepared.Add((chunk, id));
                }
                else prepared.Add((chunk, storedChunk.Id));
            }
        }
        blockInteractions.SendChunks(request.Player, register =>
        {
            if (request.Area != null && Volatile.Read(ref request.Area.Revision) != request.Revision) return;
            var chunkIds = prepared.Select(item => item.id).ToArray();
            var surfaceBlocks = context.Blocks.AsNoTracking()
                .Where(block => chunkIds.Contains(EF.Property<int?>(block, "ChunkId")!.Value) && block.Surface)
                .Select(block => new
                {
                    ChunkId = EF.Property<int?>(block, "ChunkId") ?? 0,
                    Block = new SurfaceBlock(block.X, block.Y, block.Z, block.Type, block.Health, true)
                }).ToList().ToLookup(item => item.ChunkId, item => item.Block);
            var preparedIds = prepared.ToDictionary(item => item.chunk, item => item.id);
            var neighborKeys = prepared.SelectMany(item => Faces.Select(face =>
                new ChunkKey(item.chunk.X + face.x, item.chunk.Y + face.y, item.chunk.Z + face.z)))
                .Where(key => !preparedIds.ContainsKey(key)).ToHashSet();
            var neighborXs = neighborKeys.Select(key => key.X).Distinct().ToArray();
            var neighborYs = neighborKeys.Select(key => key.Y).Distinct().ToArray();
            var neighborZs = neighborKeys.Select(key => key.Z).Distinct().ToArray();
            var neighbors = new Dictionary<ChunkKey, int>();
            foreach (var neighbor in context.Chunks.AsNoTracking()
                .Where(chunk => neighborXs.Contains(chunk.X) && neighborYs.Contains(chunk.Y) && neighborZs.Contains(chunk.Z))
                .Select(chunk => new { chunk.X, chunk.Y, chunk.Z, chunk.Id }).AsEnumerable()
                .Where(chunk => neighborKeys.Contains(new ChunkKey(chunk.X, chunk.Y, chunk.Z))))
                neighbors.TryAdd(new ChunkKey(neighbor.X, neighbor.Y, neighbor.Z), neighbor.Id);
            var neighborIds = neighbors.Values.ToArray();
            var neighborSurface = context.Blocks.AsNoTracking()
                .Where(block => neighborIds.Contains(EF.Property<int?>(block, "ChunkId")!.Value) && block.Surface)
                .Select(block => new
                {
                    ChunkId = EF.Property<int?>(block, "ChunkId")!.Value,
                    Block = new SurfaceBlock(block.X, block.Y, block.Z, block.Type, block.Health, true)
                }).ToList().ToLookup(item => item.ChunkId, item => item.Block);
            var depthPositions = prepared.ToDictionary(item => item.id, _ => new HashSet<(int x, int y, int z)>());
            foreach (var (key, id) in preparedIds.Concat(neighbors))
            foreach (var block in preparedIds.ContainsKey(key) ? surfaceBlocks[id] : neighborSurface[id])
            foreach (var face in Faces)
            {
                int x = block.X + face.x, y = block.Y + face.y, z = block.Z + face.z;
                var target = new ChunkKey(key.X + (x < 0 ? -1 : x >= WorldSettings.ChunkSize ? 1 : 0),
                    key.Y + (y < 0 ? -1 : y >= WorldSettings.ChunkSize ? 1 : 0),
                    key.Z + (z < 0 ? -1 : z >= WorldSettings.ChunkSize ? 1 : 0));
                if (preparedIds.TryGetValue(target, out int targetId))
                    depthPositions[targetId].Add(((x + WorldSettings.ChunkSize) % WorldSettings.ChunkSize,
                        (y + WorldSettings.ChunkSize) % WorldSettings.ChunkSize,
                        (z + WorldSettings.ChunkSize) % WorldSettings.ChunkSize));
            }
            bool MissingNeighbor(ChunkKey chunk, int x, int y, int z)
            {
                var key = new ChunkKey(chunk.X + x, chunk.Y + y, chunk.Z + z);
                return request.Area == null && !preparedIds.ContainsKey(key) && !neighbors.ContainsKey(key);
            }
            var depthIds = prepared.Where(item => depthPositions[item.id].Count > 0 ||
                Faces.Any(face => MissingNeighbor(item.chunk, face.x, face.y, face.z)))
                .Select(item => item.id).ToArray();
            var depthBlocks = context.Blocks.AsNoTracking()
                .Where(block => depthIds.Contains(EF.Property<int?>(block, "ChunkId")!.Value) && !block.Surface)
                .Select(block => new
                {
                    ChunkId = EF.Property<int?>(block, "ChunkId")!.Value,
                    Block = new SurfaceBlock(block.X, block.Y, block.Z, block.Type, block.Health, false)
                }).ToList().ToLookup(item => item.ChunkId, item => item.Block);
            var cutoutTypes = blockRegistry.CutoutTypes;
            var emptySurfaceIds = prepared.Where(item => !surfaceBlocks.Contains(item.id))
                .Select(item => item.id).ToArray();
            var nonemptyChunkIds = cutoutTypes.Length == 0 || emptySurfaceIds.Length == 0
                ? new HashSet<int>()
                : context.Blocks.AsNoTracking()
                    .Where(block => emptySurfaceIds.Contains(EF.Property<int?>(block, "ChunkId")!.Value))
                    .Select(block => EF.Property<int?>(block, "ChunkId")!.Value)
                    .Distinct().ToHashSet();
            var snapshots = new List<byte[]>(ChunkBatchProtocol.MaxResponseChunks);
            var coordinates = new List<(ChunkKey key, List<BlockInteractionService.SnapshotDamage> damage, byte cellSize)>(ChunkBatchProtocol.MaxResponseChunks);
            int packetSize = 1;
            void Flush()
            {
                if (snapshots.Count == 0) return;
                request.Player.Stream.SendPacket(new NetworkPacket(ChunkBatchProtocol.ResponseCode,
                    ChunkBatchProtocol.WriteResponse(snapshots)));
                foreach (var (key, damage, cellSize) in coordinates) register(key.X, key.Y, key.Z, damage, cellSize);
                snapshots.Clear();
                coordinates.Clear();
                packetSize = 1;
            }
            foreach (var (chunk, chunkId) in prepared)
            {
                if (request.Area != null && Volatile.Read(ref request.Area.Revision) != request.Revision)
                {
                    complete = false;
                    break;
                }
                if (!InRange(request, chunk)) { complete = false; continue; }
                int chunkDistance = request.Area == null ? 0 : Math.Max(Math.Abs(chunk.X - request.Center.X),
                    Math.Max(Math.Abs(chunk.Y - request.Center.Y), Math.Abs(chunk.Z - request.Center.Z)));
                byte previousCellSize = blockInteractions.SentChunkCellSize(request.Player, chunk.X, chunk.Y, chunk.Z);
                byte cellSize = request.Area == null ? (byte)1 : ChunkView.LodCellSizeWithHysteresis(
                    chunkDistance, request.Player.RenderDistance, previousCellSize);
                var blocks = surfaceBlocks[chunkId].ToList();
                bool leftMissing = MissingNeighbor(chunk, -1, 0, 0), rightMissing = MissingNeighbor(chunk, 1, 0, 0);
                bool belowMissing = MissingNeighbor(chunk, 0, -1, 0), aboveMissing = MissingNeighbor(chunk, 0, 1, 0);
                bool backMissing = MissingNeighbor(chunk, 0, 0, -1), frontMissing = MissingNeighbor(chunk, 0, 0, 1);
                foreach (var block in depthBlocks[chunkId])
                    if (depthPositions[chunkId].Contains((block.X, block.Y, block.Z)) ||
                        (block.X == 0 && leftMissing) || (block.X == WorldSettings.ChunkSize - 1 && rightMissing) ||
                        (block.Y == 0 && belowMissing) || (block.Y == WorldSettings.ChunkSize - 1 && aboveMissing) ||
                        (block.Z == 0 && backMissing) || (block.Z == WorldSettings.ChunkSize - 1 && frontMissing))
                        blocks.Add(block);
                // A chunk with no visible blocks may still contain hidden blocks next to cutouts.
                // Check the database while holding the interaction lock, not the generation result.
                if (cutoutTypes.Length > 0 && (blocks.Count > 0 || nonemptyChunkIds.Contains(chunkId)))
                {
                    var leaves = (from neighbor in context.Chunks.AsNoTracking()
                        join block in context.Blocks.AsNoTracking() on (int?)neighbor.Id equals EF.Property<int?>(block, "ChunkId")
                        where cutoutTypes.Contains(block.Type) &&
                            ((neighbor.X == chunk.X && neighbor.Y == chunk.Y && neighbor.Z == chunk.Z) ||
                             (neighbor.X == chunk.X - 1 && neighbor.Y == chunk.Y && neighbor.Z == chunk.Z && block.X == WorldSettings.ChunkSize - 1) ||
                             (neighbor.X == chunk.X + 1 && neighbor.Y == chunk.Y && neighbor.Z == chunk.Z && block.X == 0) ||
                             (neighbor.X == chunk.X && neighbor.Y == chunk.Y - 1 && neighbor.Z == chunk.Z && block.Y == WorldSettings.ChunkSize - 1) ||
                             (neighbor.X == chunk.X && neighbor.Y == chunk.Y + 1 && neighbor.Z == chunk.Z && block.Y == 0) ||
                             (neighbor.X == chunk.X && neighbor.Y == chunk.Y && neighbor.Z == chunk.Z - 1 && block.Z == WorldSettings.ChunkSize - 1) ||
                             (neighbor.X == chunk.X && neighbor.Y == chunk.Y && neighbor.Z == chunk.Z + 1 && block.Z == 0))
                        select new { Cx = neighbor.X, Cy = neighbor.Y, Cz = neighbor.Z, block.X, block.Y, block.Z }).ToArray();
                    if (leaves.Length > 0)
                    {
                        var visible = blocks.Select(block => (block.X, block.Y, block.Z)).ToHashSet();
                        var positions = new HashSet<(int x, int y, int z)>();
                        foreach (var leaf in leaves)
                        {
                            int x = (leaf.Cx - chunk.X) * WorldSettings.ChunkSize + leaf.X;
                            int y = (leaf.Cy - chunk.Y) * WorldSettings.ChunkSize + leaf.Y;
                            int z = (leaf.Cz - chunk.Z) * WorldSettings.ChunkSize + leaf.Z;
                            positions.Add((x, y, z));
                            positions.Add((x - 1, y, z)); positions.Add((x + 1, y, z));
                            positions.Add((x, y - 1, z)); positions.Add((x, y + 1, z));
                            positions.Add((x, y, z - 1)); positions.Add((x, y, z + 1));
                        }
                        foreach (var block in context.Blocks.AsNoTracking()
                            .Where(block => EF.Property<int?>(block, "ChunkId") == chunkId && !block.Surface)
                            .Select(block => new SurfaceBlock(block.X, block.Y, block.Z, block.Type, block.Health, false)))
                            if (positions.Contains((block.X, block.Y, block.Z)) && visible.Add((block.X, block.Y, block.Z)))
                                blocks.Add(block);
                    }
                }
                if (blocks.Count == 0)
                {
                    if (previousCellSize != 0)
                    {
                        var empty = new ChunkData { X = chunk.X, Y = chunk.Y, Z = chunk.Z,
                            Size = WorldSettings.ChunkSize, LodCellSize = cellSize }.Serialize();
                        request.Player.Stream.SendPacket(new NetworkPacket(1, empty));
                    }
                    register(chunk.X, chunk.Y, chunk.Z, [], cellSize);
                    continue;
                }
                var damage = cellSize == 1
                    ? blocks.Where(block => block.Health != 20 && block.Health > 0)
                        .Select(block => new BlockInteractionService.SnapshotDamage(block.X, block.Y, block.Z, block.Type, block.Health, block.Surface))
                        .ToList()
                    : new List<BlockInteractionService.SnapshotDamage>();
                var typeIndices = new Dictionary<string, byte>(StringComparer.Ordinal);
                var typeList = new List<string>();
                var blockData = new List<BlockData>(blocks.Count);
                foreach (var block in blocks)
                {
                    if (!typeIndices.TryGetValue(block.Type, out byte typeIndex))
                    {
                        typeIndex = checked((byte)typeList.Count);
                        typeIndices.Add(block.Type, typeIndex);
                        typeList.Add(block.Type);
                    }
                    blockData.Add(new BlockData { X = block.X, Y = block.Y, Z = block.Z, T = typeIndex, Surface = block.Surface });
                }

                var data = new ChunkData
                {
                    X = chunk.X,
                    Y = chunk.Y,
                    Z = chunk.Z,
                    Size = WorldSettings.ChunkSize,
                    LodCellSize = cellSize,
                    Blocks = [.. blockData],
                    TypeSet = [.. typeList]
};
                if (cellSize > 1) ChunkView.Downsample(data, cellSize);
                byte[] serialized = data.Serialize();
                if (!request.Bulk)
                {
                    request.Player.Stream.SendPacket(new NetworkPacket(1, serialized));
                    register(chunk.X, chunk.Y, chunk.Z, damage, cellSize);
                    continue;
                }
                if (serialized.Length + 5 > ushort.MaxValue)
                {
                    Flush();
                    if (serialized.Length > ushort.MaxValue)
                        throw new InvalidOperationException($"Chunk ({chunk.X}, {chunk.Y}, {chunk.Z}) exceeds the packet limit.");
                    request.Player.Stream.SendPacket(new NetworkPacket(1, serialized));
                    register(chunk.X, chunk.Y, chunk.Z, damage, cellSize);
                    continue;
                }
                if (packetSize + sizeof(int) + serialized.Length > ushort.MaxValue ||
                    snapshots.Count == ChunkBatchProtocol.MaxResponseChunks) Flush();
                snapshots.Add(serialized);
                coordinates.Add((chunk, damage, cellSize));
                packetSize += sizeof(int) + serialized.Length;
            }
            Flush();

            if (request.Area != null && Volatile.Read(ref request.Area.Revision) == request.Revision)
            {
                var targets = new Dictionary<ChunkKey, HashSet<(int x, int y, int z)>>();
                foreach (var (key, id) in preparedIds)
                foreach (var block in surfaceBlocks[id])
                foreach (var face in Faces)
                {
                    int x = block.X + face.x, y = block.Y + face.y, z = block.Z + face.z;
                    if (x >= 0 && x < WorldSettings.ChunkSize && y >= 0 && y < WorldSettings.ChunkSize &&
                        z >= 0 && z < WorldSettings.ChunkSize) continue;
                    var target = new ChunkKey(key.X + (x < 0 ? -1 : x >= WorldSettings.ChunkSize ? 1 : 0),
                        key.Y + (y < 0 ? -1 : y >= WorldSettings.ChunkSize ? 1 : 0),
                        key.Z + (z < 0 ? -1 : z >= WorldSettings.ChunkSize ? 1 : 0));
                    if (!neighbors.ContainsKey(target) ||
                        !blockInteractions.HasSentChunk(request.Player, target.X, target.Y, target.Z)) continue;
                    if (!targets.TryGetValue(target, out var positions)) targets[target] = positions = [];
                    positions.Add(((x + WorldSettings.ChunkSize) % WorldSettings.ChunkSize,
                        (y + WorldSettings.ChunkSize) % WorldSettings.ChunkSize,
                        (z + WorldSettings.ChunkSize) % WorldSettings.ChunkSize));
                }
                var targetIds = targets.Keys.ToDictionary(key => neighbors[key]);
                var ids = targetIds.Keys.ToArray();
                if (ids.Length > 0)
                {
                    var targetXs = targets.Values.SelectMany(positions => positions).Select(position => position.x).Distinct().ToArray();
                    var targetYs = targets.Values.SelectMany(positions => positions).Select(position => position.y).Distinct().ToArray();
                    var targetZs = targets.Values.SelectMany(positions => positions).Select(position => position.z).Distinct().ToArray();
                    foreach (var item in context.Blocks.AsNoTracking()
                        .Where(block => ids.Contains(EF.Property<int?>(block, "ChunkId")!.Value) && !block.Surface &&
                            targetXs.Contains(block.X) && targetYs.Contains(block.Y) && targetZs.Contains(block.Z) &&
                            (block.X == 0 || block.X == WorldSettings.ChunkSize - 1 ||
                             block.Y == 0 || block.Y == WorldSettings.ChunkSize - 1 ||
                             block.Z == 0 || block.Z == WorldSettings.ChunkSize - 1))
                        .Select(block => new { Id = EF.Property<int?>(block, "ChunkId")!.Value,
                            block.X, block.Y, block.Z, block.Type, block.Health }))
                    {
                        var target = targetIds[item.Id];
                        if (targets[target].Contains((item.X, item.Y, item.Z)))
                            blockInteractions.SendDepthBlock(request.Player, target.X, target.Y, target.Z,
                                new(item.X, item.Y, item.Z, item.Type, item.Health));
                    }
                }
            }
        });
        return complete;
    }

    private static int StoreGeneratedChunk(GameContext context, ChunkKey chunk, List<Block> blocks)
    {
        context.Database.OpenConnection();
        try
        {
            var connection = (SqliteConnection)context.Database.GetDbConnection();
            using var transaction = connection.BeginTransaction();
            using var insertChunk = connection.CreateCommand();
            insertChunk.Transaction = transaction;
            insertChunk.CommandText = "INSERT INTO Chunks (X, Y, Z) VALUES ($x, $y, $z) RETURNING Id";
            insertChunk.Parameters.AddWithValue("$x", chunk.X);
            insertChunk.Parameters.AddWithValue("$y", chunk.Y);
            insertChunk.Parameters.AddWithValue("$z", chunk.Z);
            int id = checked((int)(long)insertChunk.ExecuteScalar()!);

            if (blocks.Count > 0)
            {
                using var insertBlock = connection.CreateCommand();
                insertBlock.Transaction = transaction;
                insertBlock.CommandText = """
                    INSERT INTO Blocks (ChunkId, X, Y, Z, Type, Surface, Opaque, Health)
                    VALUES ($chunk, $x, $y, $z, $type, $surface, $opaque, $health)
                    """;
                insertBlock.Parameters.AddWithValue("$chunk", id);
                var x = insertBlock.Parameters.Add("$x", SqliteType.Integer);
                var y = insertBlock.Parameters.Add("$y", SqliteType.Integer);
                var z = insertBlock.Parameters.Add("$z", SqliteType.Integer);
                var type = insertBlock.Parameters.Add("$type", SqliteType.Text);
                var surface = insertBlock.Parameters.Add("$surface", SqliteType.Integer);
                var opaque = insertBlock.Parameters.Add("$opaque", SqliteType.Integer);
                var health = insertBlock.Parameters.Add("$health", SqliteType.Integer);
                insertBlock.Prepare();
                foreach (var block in blocks)
                {
                    x.Value = block.X;
                    y.Value = block.Y;
                    z.Value = block.Z;
                    type.Value = block.Type;
                    surface.Value = block.Surface;
                    opaque.Value = block.Opaque;
                    // Match EF's configured database default for an unset health value.
                    health.Value = block.Health == 0 ? 20 : block.Health;
                    insertBlock.ExecuteNonQuery();
                }
            }
            transaction.Commit();
            return id;
        }
        finally
        {
            context.Database.CloseConnection();
        }
    }

    private static bool InRange(NetworkPlayer player, ChunkKey chunk)
    {
        lock (Server.SyncRoot)
        {
            if (!player.Connected || player.Player == null || !player.HasTransform) return false;
            int centerX = (int)Math.Floor(player.Transform.PositionX / WorldSettings.ChunkSize);
            int centerY = (int)Math.Floor(player.Transform.PositionY / WorldSettings.ChunkSize);
            int centerZ = (int)Math.Floor(player.Transform.PositionZ / WorldSettings.ChunkSize);
            return Math.Abs((long)chunk.X - centerX) <= WorldSettings.MaxRenderDistance &&
                Math.Abs((long)chunk.Y - centerY) <= WorldSettings.MaxRenderDistance &&
                Math.Abs((long)chunk.Z - centerZ) <= WorldSettings.MaxRenderDistance;
        }
    }

    private static bool InRange(Request request, ChunkKey chunk)
    {
        if (request.Area == null) return InRange(request.Player, chunk);
        lock (Server.SyncRoot)
        {
            var player = request.Player;
            if (!player.Connected || player.Player == null || !player.HasTransform) return false;
            int x = (int)Math.Floor(player.Transform.PositionX / WorldSettings.ChunkSize);
            int y = (int)Math.Floor(player.Transform.PositionY / WorldSettings.ChunkSize);
            int z = (int)Math.Floor(player.Transform.PositionZ / WorldSettings.ChunkSize);
            return Math.Abs((long)request.Center.X - x) <= 1 &&
                Math.Abs((long)request.Center.Y - y) <= 1 &&
                Math.Abs((long)request.Center.Z - z) <= 1 &&
                Math.Abs((long)chunk.X - x) <= WorldSettings.MaxRenderDistance + 1 &&
                Math.Abs((long)chunk.Y - y) <= WorldSettings.MaxRenderDistance + 1 &&
                Math.Abs((long)chunk.Z - z) <= WorldSettings.MaxRenderDistance + 1;
        }
    }
}
