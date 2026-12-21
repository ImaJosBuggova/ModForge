using System.Threading.Channels;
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

    private readonly record struct ChunkKey(int X, int Y, int Z);
    private readonly record struct Request(NetworkPlayer Player, ChunkKey Chunk);
    private readonly record struct SurfaceBlock(byte X, byte Y, byte Z, string Type);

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

        if (requests.Writer.TryWrite(new Request(player, key))) return true;

        Console.Error.WriteLine($"Chunk request queue is full; deferred chunk ({key.X}, {key.Y}, {key.Z}) for player {player.Id}.");
        return false;
    }

    private async Task ProcessRequests()
    {
        await foreach (var request in requests.Reader.ReadAllAsync())
        {
            try
            {
                Process(request);
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException or
                DbUpdateException or SqliteException or InvalidOperationException or ArgumentException or
                NotSupportedException)
            {
                Console.Error.WriteLine($"Failed to load chunk ({request.Chunk.X}, {request.Chunk.Y}, {request.Chunk.Z}) for player {request.Player.Id}: {exception.Message}");
            }
        }
    }

    private void Process(Request request)
    {
        var chunk = request.Chunk;
        if (!InRange(request.Player, chunk)) return;
        using var context = dbFactory.CreateDbContext();
        int chunkId;
        lock (chunkLocks[(int)((uint)chunk.GetHashCode() % (uint)chunkLocks.Length)])
        {
            if (!InRange(request.Player, chunk)) return;
            var storedChunk = context.Chunks.AsNoTracking().FirstOrDefault(value =>
                value.X == chunk.X && value.Y == chunk.Y && value.Z == chunk.Z);
            if (storedChunk == null)
            {
                storedChunk = context.Chunks.Add(new Chunk
                {
                    X = chunk.X,
                    Y = chunk.Y,
                    Z = chunk.Z,
                    Blocks = worldGen.GenerateChunkBlocks(chunk.X, chunk.Y, chunk.Z)
                }).Entity;
                context.SaveChanges();
                context.ChangeTracker.Clear();
            }

            chunkId = storedChunk.Id;
        }
        blockInteractions.SendChunk(request.Player, chunk.X, chunk.Y, chunk.Z, () =>
            {
                if (!InRange(request.Player, chunk)) return false;
                var blocks = context.Blocks.AsNoTracking()
                    .Where(block => EF.Property<int?>(block, "ChunkId") == chunkId && block.Surface)
                    .Select(block => new SurfaceBlock(block.X, block.Y, block.Z, block.Type))
                    .ToList();
                var cutoutTypes = blockRegistry.CutoutTypes;
                // A chunk with no visible blocks may still contain hidden blocks next to cutouts.
                // Check the database while holding the interaction lock, not the generation result.
                if (cutoutTypes.Length > 0 && (blocks.Count > 0 ||
                    context.Blocks.AsNoTracking().Any(block => EF.Property<int?>(block, "ChunkId") == chunkId)))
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
                            .Select(block => new SurfaceBlock(block.X, block.Y, block.Z, block.Type)))
                            if (positions.Contains((block.X, block.Y, block.Z)) && visible.Add((block.X, block.Y, block.Z)))
                                blocks.Add(block);
                    }
                }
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
                    blockData.Add(new BlockData { X = block.X, Y = block.Y, Z = block.Z, T = typeIndex });
                }

                request.Player.Stream.SendPacket(new NetworkPacket(1, new ChunkData
                {
                    X = chunk.X,
                    Y = chunk.Y,
                    Z = chunk.Z,
                    Size = WorldSettings.ChunkSize,
                    Blocks = [.. blockData],
                    TypeSet = [.. typeList]
                }.Serialize()));
                return true;
            });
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
}
