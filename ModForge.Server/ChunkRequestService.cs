using System.Collections.Concurrent;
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
    private readonly Channel<Request> requests = Channel.CreateBounded<Request>(new BoundedChannelOptions(QueueCapacity)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = false,
        SingleWriter = false
    });
    private readonly ConcurrentDictionary<ChunkKey, object> chunkLocks = new();
    private readonly Task[] workers;

    private readonly record struct ChunkKey(int X, int Y, int Z);
    private readonly record struct Request(NetworkPlayer Player, ChunkKey Chunk);
    private readonly record struct SurfaceBlock(byte X, byte Y, byte Z, string Type);

    public ChunkRequestService(DbFactory dbFactory, WorldGen worldGen, BlockInteractionService blockInteractions)
    {
        this.dbFactory = dbFactory;
        this.worldGen = worldGen;
        this.blockInteractions = blockInteractions;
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
        lock (chunkLocks.GetOrAdd(chunk, static _ => new object()))
        {
            if (!InRange(request.Player, chunk)) return;
            using var context = dbFactory.CreateDbContext();
            var storedChunk = context.Chunks.FirstOrDefault(value =>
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
            }

            int chunkId = storedChunk.Id;
            blockInteractions.SendChunk(request.Player, chunk.X, chunk.Y, chunk.Z, () =>
            {
                if (!InRange(request.Player, chunk)) return false;
                var blocks = context.Blocks.AsNoTracking()
                    .Where(block => EF.Property<int?>(block, "ChunkId") == chunkId && block.Surface)
                    .Select(block => new SurfaceBlock(block.X, block.Y, block.Z, block.Type))
                    .ToArray();
                var typeIndices = new Dictionary<string, byte>(StringComparer.Ordinal);
                var typeList = new List<string>();
                var blockData = new List<BlockData>(blocks.Length);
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
                Math.Abs((long)chunk.Y - centerY) <= WorldSettings.VerticalChunkRange &&
                Math.Abs((long)chunk.Z - centerZ) <= WorldSettings.MaxRenderDistance;
        }
    }
}
