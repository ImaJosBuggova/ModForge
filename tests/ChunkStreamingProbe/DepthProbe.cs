using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server;
using ModForge.Server.Model;

static class DepthProbe
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Run()
    {
        string database = Path.GetFullPath("tests/ChunkStreamingProbe/depth-probe.db");
        if (File.Exists(database)) throw new Exception("Depth probe database already exists.");
        try
        {
            var factory = new DbFactory(database);
            Player player;
            using (var context = factory.CreateDbContext())
            {
                player = new Player { Username = "depth-tester" };
                context.Players.Add(player);
                context.Chunks.Add(new Chunk { X = 0, Y = 0, Z = -1, Blocks = [
                    new Block { X = 8, Y = 2, Z = 14, Type = "Probe.Block", Surface = true, Health = 1 },
                    new Block { X = 8, Y = 2, Z = 13, Type = "Probe.Block", Health = 1 },
                    new Block { X = 8, Y = 2, Z = 12, Type = "Probe.Block", Health = 1 },
                    new Block { X = 8, Y = 2, Z = 11, Type = "Probe.Block", Health = 1 },
                    new Block { X = 4, Y = 0, Z = 4, Type = "Probe.Block", Surface = true }
                ] });
                context.Chunks.Add(new Chunk { X = 0, Y = -1, Z = -1, Blocks = [
                    new Block { X = 4, Y = 15, Z = 4, Type = "Probe.Block", Health = 7 },
                    new Block { X = 4, Y = 14, Z = 4, Type = "Probe.Block" }
                ] });
                context.Chunks.Add(new Chunk { X = 2, Y = 0, Z = -1, Blocks = [
                    new Block { X = 15, Y = 4, Z = 4, Type = "Probe.Block" }
                ] });
                context.SaveChanges();
            }

            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            using var client = new TcpClient();
            client.Connect((IPEndPoint)listener.LocalEndpoint);
            client.GetStream().ReadTimeout = 10000;
            using var socket = listener.AcceptTcpClient();
            var connection = new NetworkPlayer(socket) { Player = player, HasTransform = true,
                Transform = new PlayerTransformData { PositionX = 8 } };
            Server.Players.TryAdd(connection, 0);
            var registry = BlockRegistry.Create([]);
            registry.Register(new BlockDefinition("probe:block", "Probe.Block", 1));
            var generator = new EmptyDepthWorld();
            var geometry = new WorldGeometry(factory, generator, registry);
            var interactions = new BlockInteractionService(factory, generator,
                new InventoryService(factory, geometry, registry), registry, geometry.Invalidate);
            var requests = new ChunkRequestService(factory, generator, interactions, registry);
            ChunkData Snapshot(int x, int y, int z)
            {
                Check(requests.TryQueue(connection, new ChunkRequestData { X = x, Y = y, Z = z }), "request rejected");
                while (true)
                {
                    var packet = client.GetStream().HandlePacket() ?? throw new Exception("snapshot missing");
                    if (packet.Code == 1) return packet.AsType<ChunkData>();
                }
            }
            var main = Snapshot(0, 0, -1);
            Check(main.Blocks.Any(block => block.X == 8 && block.Y == 2 && block.Z == 13) &&
                !main.Blocks.Any(block => block.X == 8 && block.Y == 2 && block.Z == 12),
                "snapshot must include exactly one inner layer");
            var below = Snapshot(0, -1, -1);
            Check(below.Blocks.Any(block => block.X == 4 && block.Y == 15 && block.Z == 4 && !block.Surface) &&
                !below.Blocks.Any(block => block.X == 4 && block.Y == 14 && block.Z == 4),
                "surface depth across vertical chunk boundary is incorrect");
            var damage = client.GetStream().HandlePacket() ?? throw new Exception("depth health missing");
            Check(damage.Code == BlockInteractionProtocol.UpdateCode &&
                BlockInteractionProtocol.TryReadUpdate(damage.Data, out var damaged) &&
                damaged is { X: 4, Y: -1, Z: -12, Health: 7, Surface: false }, "depth health or surface flag was not preserved");
            var unknownBoundary = Snapshot(2, 0, -1);
            Check(unknownBoundary.Blocks.Length == 1, "boundary depth was omitted before its neighbor existed");

            var mine = new BlockInteractionRequest(BlockInteractionProtocol.Mine, 8, 2, -2, 5, 0);
            var payload = new byte[BlockInteractionProtocol.RequestSize + 4];
            BlockInteractionProtocol.WriteRequest(mine).CopyTo(payload, 0);
            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(BlockInteractionProtocol.RequestSize), 42);
            interactions.HandlePacket(connection, new NetworkPacket(BlockInteractionProtocol.PredictedRequestCode, payload));
            var confirmation = client.GetStream().HandlePacket() ?? throw new Exception("prediction confirmation missing");
            Check(confirmation.Code == BlockInteractionProtocol.PredictionResultCode &&
                BlockInteractionProtocol.TryReadPredictionResult(confirmation.Data, out int id, out var updates) &&
                id == 42 && updates.Any(update => update.Z == -3 && update.Health == 1 && update.Surface),
                "prediction did not confirm the exposed block");
            var depth = client.GetStream().HandlePacket() ?? throw new Exception("replacement depth missing");
            Check(depth.Code == BlockInteractionProtocol.UpdateCode &&
                BlockInteractionProtocol.TryReadUpdate(depth.Data, out var added) &&
                added is { X: 8, Y: 2, Z: -4, Health: 1, Surface: false }, "new depth was not sent after mining");
            connection.LastMineTicks = 0;
            BlockInteractionProtocol.WriteRequest(mine with { Z = -3 }).CopyTo(payload, 0);
            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(BlockInteractionProtocol.RequestSize), 43);
            interactions.HandlePacket(connection, new NetworkPacket(BlockInteractionProtocol.PredictedRequestCode, payload));
            confirmation = client.GetStream().HandlePacket() ?? throw new Exception("second confirmation missing");
            Check(confirmation.Code == BlockInteractionProtocol.PredictionResultCode &&
                BlockInteractionProtocol.TryReadPredictionResult(confirmation.Data, out id, out updates) &&
                id == 43 && updates.Any(update => update.Z == -4), "second block was not exposed");
            depth = client.GetStream().HandlePacket() ?? throw new Exception("second replacement depth missing");
            Check(depth.Code == BlockInteractionProtocol.UpdateCode &&
                BlockInteractionProtocol.TryReadUpdate(depth.Data, out added) &&
                added is { X: 8, Y: 2, Z: -5, Health: 1 }, "depth was not replenished after repeated mining");
            using (var context = factory.CreateDbContext())
                Check(!context.Blocks.Single(block => block.X == 8 && block.Y == 2 && block.Z == 11).Surface,
                    "depth block was incorrectly marked as exposed");
            Server.Players.TryRemove(connection, out _);
            CheckAreaDepth(factory, player, registry);
            Console.WriteLine("Surface depth streaming and mining passed");
        }
        finally
        {
            foreach (string suffix in new[] { "", "-wal", "-shm" })
                if (File.Exists(database + suffix)) File.Delete(database + suffix);
        }
    }

    private static void CheckAreaDepth(DbFactory factory, Player player, BlockRegistry registry)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        client.Connect((IPEndPoint)listener.LocalEndpoint);
        client.GetStream().ReadTimeout = 30000;
        using var socket = listener.AcceptTcpClient();
        var connection = new NetworkPlayer(socket) { Player = player, HasTransform = true,
            Transform = new PlayerTransformData { PositionX = 8 * WorldSettings.ChunkSize } };
        var generator = new BoundaryDepthWorld();
        var geometry = new WorldGeometry(factory, generator, registry);
        var interactions = new BlockInteractionService(factory, generator,
            new InventoryService(factory, geometry, registry), registry, geometry.Invalidate);
        var requests = new ChunkRequestService(factory, generator, interactions, registry);
        requests.QueueArea(connection, 100, 8, 0, 0, 2);
        bool depthReceived = false, surfaceReceived = false;
        int snapshotCount = 0;
        while (true)
        {
            var packet = client.GetStream().HandlePacket() ?? throw new Exception("area response missing");
            if (packet.Code == ChunkBatchProtocol.AreaCode)
            {
                Check(ChunkBatchProtocol.TryReadAreaResult(packet.Data, out int id, out bool success) &&
                    id == 100 && success, "depth area failed");
                break;
            }
            if (packet.Code == BlockInteractionProtocol.UpdateCode &&
                BlockInteractionProtocol.TryReadUpdate(packet.Data, out var update) &&
                update is { X: 143, Y: 2, Z: 2, Health: 7 }) depthReceived = true;
            if (packet.Code != ChunkBatchProtocol.ResponseCode) continue;
            Check(ChunkBatchProtocol.TryReadResponse(packet.Data, out var snapshots), "invalid depth area snapshot");
            foreach (var snapshot in snapshots)
            {
                var data = new ChunkData();
                data.Deserialize(snapshot);
                snapshotCount++;
                Check((data.X, data.Y, data.Z) != (8, 0, 0),
                    "deep chunk without known surface sent unnecessary boundary blocks");
                if ((data.X, data.Y, data.Z) == (9, 0, 0)) surfaceReceived = true;
            }
        }
        Check(snapshotCount == 1 && surfaceReceived && depthReceived,
            "deep chunks were streamed or later surface did not supply neighboring depth");
    }

    private sealed class EmptyDepthWorld : WorldGen
    {
        public override List<Block> GetChunkBlocks(int x, int y, int z) => [];
    }

    private sealed class BoundaryDepthWorld : WorldGen
    {
        public override List<Block> GetChunkBlocks(int x, int y, int z) => (x, y, z) switch
        {
            (8, 0, 0) => [
                new Block { X = 15, Y = 2, Z = 2, Type = "Probe.Block", Health = 7 },
                new Block { X = 0, Y = 4, Z = 4, Type = "Probe.Block" }],
            (9, 0, 0) => [new Block { X = 0, Y = 2, Z = 2, Type = "Probe.Block", Surface = true }],
            _ => [new Block { X = 0, Y = 0, Z = 0, Type = "Probe.Block" }]
        };
    }
}
