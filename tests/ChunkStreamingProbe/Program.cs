using System.Net;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server;
using ModForge.Server.Model;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

string database = Path.GetFullPath("tests/ChunkStreamingProbe/chunk-streaming-probe.db");
if (File.Exists(database)) throw new Exception("Probe database already exists.");
try
{
    var factory = new DbFactory(database);
    var generator = new CountingWorld();
    var registry = BlockRegistry.Create([typeof(BaseMod.Server.BaseWorldGen).Assembly]);
    var geometry = new WorldGeometry(factory, generator, registry);
    var interactions = new BlockInteractionService(factory, generator,
        new InventoryService(factory, geometry, registry), registry, geometry.Invalidate);
    Player player;
    using (var context = factory.CreateDbContext())
    {
        player = new Player { Username = "chunk-stream-tester" };
        context.Players.Add(player);
        context.SaveChanges();
    }

    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    using var peer = new TcpClient();
    peer.Connect((IPEndPoint)listener.LocalEndpoint);
    using var socket = listener.AcceptTcpClient();
    var networkPlayer = new NetworkPlayer(socket)
        { Player = player, HasTransform = true, Transform = new PlayerTransformData() };
    var requests = new ChunkRequestService(factory, generator, interactions, registry);
    peer.GetStream().ReadTimeout = 15000;
    ChunkData ReadSnapshot()
    {
        while (true)
        {
            var packet = peer.GetStream().HandlePacket() ?? throw new Exception("chunk snapshot missing");
            if (packet.Code == 1) return packet.AsType<ChunkData>();
        }
    }
    const int count = 12;
    for (int i = 0; i < count; i++)
        Check(requests.TryQueue(networkPlayer, new ChunkRequestData { X = 0, Y = 0, Z = 0 }), "request rejected");
    for (int i = 0; i < count; i++)
        Check(ReadSnapshot().Blocks.Length == 0, "empty snapshot contained blocks");
    Check(generator.Calls == 1, "same chunk was generated more than once");
    using (var context = factory.CreateDbContext())
    {
        var chunk = context.Chunks.Single(value => value.X == 0 && value.Y == 0 && value.Z == 0);
        Check(!context.Blocks.Any(), "empty chunk was not saved empty");
        chunk.Blocks.Add(new Block { X = 2, Y = 2, Z = 2, Type = "Probe.Visible", Surface = true });
        chunk.Blocks.Add(new Block { X = 3, Y = 2, Z = 2, Type = "Probe.Hidden", Surface = false });
        context.SaveChanges();
    }
    Check(requests.TryQueue(networkPlayer, new ChunkRequestData { X = 0, Y = 0, Z = 0 }), "request rejected");
    var changed = ReadSnapshot();
    Check(changed.Blocks.Length == 1 && changed.TypeSet[changed.Blocks[0].T] == "Probe.Visible",
        "snapshot ignored saved edits or included hidden blocks");
    Check(generator.Calls == 1, "saved empty chunk was regenerated");
    using (var context = factory.CreateDbContext())
    {
        var chunk = context.Chunks.Single(value => value.X == 0 && value.Y == 0 && value.Z == 0);
        context.Blocks.Remove(context.Blocks.Single(block => block.Type == "Probe.Visible"));
        chunk.Blocks.Add(new Block { X = 4, Y = 2, Z = 2, Type = "BaseMod.Client.LeavesBlock", Surface = false });
        context.SaveChanges();
    }
    Check(requests.TryQueue(networkPlayer, new ChunkRequestData { X = 0, Y = 0, Z = 0 }), "request rejected");
    var cutout = ReadSnapshot();
    Check(cutout.Blocks.Length == 2 &&
        cutout.TypeSet.Contains("Probe.Hidden") && cutout.TypeSet.Contains("BaseMod.Client.LeavesBlock"),
        "hidden blocks next to cutouts were omitted");
    using (var context = factory.CreateDbContext())
    {
        var chunk = context.Chunks.Single(value => value.X == 0 && value.Y == 0 && value.Z == 0);
        context.Blocks.RemoveRange(context.Blocks);
        chunk.Blocks.Add(new Block { X = 15, Y = 2, Z = 2, Type = "Probe.Boundary", Surface = false });
        context.Chunks.Add(new Chunk { X = 1, Y = 0, Z = 0, Blocks =
            [new Block { X = 0, Y = 2, Z = 2, Type = "BaseMod.Client.LeavesBlock", Surface = false }] });
        context.SaveChanges();
    }
    Check(requests.TryQueue(networkPlayer, new ChunkRequestData { X = 0, Y = 0, Z = 0 }), "request rejected");
    var boundary = ReadSnapshot();
    Check(boundary.Blocks.Length == 1 && boundary.TypeSet[boundary.Blocks[0].T] == "Probe.Boundary",
        "hidden boundary block next to neighboring cutout was omitted");

    Parallel.For(0, 20, i => generator.GenerateChunkBlocks(i + 10, 0, 0));
    Check(!generator.ConcurrentCalls, "loaded mod world generator was entered concurrently");
    TerrainRegression.Run();
    Console.WriteLine("Chunk streaming probe passed");
}
finally
{
    foreach (string suffix in new[] { "", "-wal", "-shm" })
        if (File.Exists(database + suffix)) File.Delete(database + suffix);
}

sealed class CountingWorld : WorldGen
{
    private int active;
    public int Calls;
    public bool ConcurrentCalls;

    public override List<Block> GetChunkBlocks(int x, int y, int z)
    {
        if (Interlocked.Increment(ref active) != 1) ConcurrentCalls = true;
        Interlocked.Increment(ref Calls);
        Thread.Sleep(5);
        Interlocked.Decrement(ref active);
        return [];
    }
}
