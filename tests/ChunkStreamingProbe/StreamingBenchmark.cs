using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Buffers.Binary;
using BaseMod.Server;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server;
using ModForge.Server.Model;

static class StreamingBenchmark
{
    public static void Run()
    {
        string path = Path.Combine(Path.GetTempPath(), $"modforge-stream-{Guid.NewGuid():N}.db");
        try
        {
            var factory = new DbFactory(path);
            var generator = new MeasuredWorld();
            var registry = BlockRegistry.Create([typeof(BaseWorldGen).Assembly]);
            var geometry = new WorldGeometry(factory, generator, registry);
            var interactions = new BlockInteractionService(factory, generator,
                new InventoryService(factory, geometry, registry), registry, geometry.Invalidate);
            Player player;
            using (var context = factory.CreateDbContext())
            {
                player = new Player { Username = "stream-benchmark" };
                context.Players.Add(player);
                context.SaveChanges();
            }
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            using var peer = new TcpClient { NoDelay = true };
            peer.Connect((IPEndPoint)listener.LocalEndpoint);
            using var socket = listener.AcceptTcpClient();
            var networkPlayer = new NetworkPlayer(socket)
                { Player = player, HasTransform = true, Transform = new PlayerTransformData() };
            var service = new ChunkRequestService(factory, generator, interactions, registry);
            peer.GetStream().ReadTimeout = 120000;
            var stopwatch = Stopwatch.StartNew();
            service.QueueArea(networkPlayer, 1, 0, 0, 0, 2);
            int count = 0;
            long first = 0, initial = 0;
            while (true)
            {
                var packet = peer.GetStream().HandlePacket() ?? throw new Exception("Missing benchmark response");
                if (packet.Code == ChunkBatchProtocol.AreaCode)
                {
                    if (BinaryPrimitives.ReadInt32LittleEndian(packet.Data) != 1)
                        throw new Exception("Unexpected benchmark completion");
                    break;
                }
                if (packet.Code == ChunkBatchProtocol.EmptyChunksCode)
                {
                    if (!ChunkBatchProtocol.TryReadEmptyChunks(packet.Data, out var empty))
                        throw new Exception("Invalid empty chunk response");
                    count += empty.Length;
                    if (first == 0) first = stopwatch.ElapsedMilliseconds;
                    if (initial == 0 && count >= 27) initial = stopwatch.ElapsedMilliseconds;
                    continue;
                }
                if (packet.Code != ChunkBatchProtocol.ResponseCode) continue;
                if (!ChunkBatchProtocol.TryReadResponse(packet.Data, out var snapshots))
                    throw new Exception("Invalid benchmark response");
                count += snapshots.Length;
                if (first == 0) first = stopwatch.ElapsedMilliseconds;
                if (initial == 0 && count >= 27) initial = stopwatch.ElapsedMilliseconds;
            }
            Console.WriteLine($"Terrain streaming: first={first}ms, first27={initial}ms, {count} chunks={stopwatch.ElapsedMilliseconds}ms, generation={generator.ElapsedMs:F0}ms");
            if (count != 125) throw new Exception($"Expected 125 chunks, got {count}");
        }
        finally
        {
            foreach (string suffix in new[] { "", "-wal", "-shm" })
                if (File.Exists(path + suffix)) File.Delete(path + suffix);
        }
    }

    private sealed class MeasuredWorld : WorldGen
    {
        private readonly BaseWorldGen inner = new();
        public double ElapsedMs;
        public override List<Block> GetChunkBlocks(int x, int y, int z)
        {
            long start = Stopwatch.GetTimestamp();
            var blocks = inner.GetChunkBlocks(x, y, z);
            ElapsedMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            return blocks;
        }
    }
}
