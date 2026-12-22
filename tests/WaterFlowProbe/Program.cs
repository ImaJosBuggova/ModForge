using System.Numerics;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server;
using ModForge.Server.Model;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

string database = Path.GetFullPath("tests/WaterFlowProbe/water-probe.db");
if (File.Exists(database)) throw new Exception("Probe database already exists.");
try
{
    var factory = new DbFactory(database);
    var registry = BlockRegistry.Create([typeof(BaseMod.Server.Water).Assembly, typeof(ProbeFluid).Assembly]);
    Check(registry.TryGetBlock("BaseMod.Client.WaterBlock", out var water) && !water.Solid &&
        !water.Opaque && water.FlowBlockTypes?.Count == 7, "water registration");
    Check(registry.TryGet("base:iron", out var iron) && iron.BlockType == "BaseMod.Client.IronBlock" &&
        iron.Solid && iron.Opaque, "iron block registration");
    Check(registry.TryGetFluid("Probe.Client.SyrupFlow1", out var syrup, out int syrupLevel) &&
        syrupLevel == 1 && syrup.FlowBlockTypes?.Count == 3, "reflected mod fluid registration");
    var mixed = FluidFlow.Evaluate(syrup, new[]
    {
        new FluidNeighbor<BlockDefinition>(water, 0, 7, false),
        new FluidNeighbor<BlockDefinition>(syrup, 1, 3, false)
    });
    Check(mixed is { Level: 2 } && ReferenceEquals(mixed.Value.Fluid, syrup),
        "different fluid replaced existing flow");
    Check(FluidFlow.Evaluate<BlockDefinition>(null,
        [new(syrup, 0, 3, true)]) is { Level: 1 }, "falling fluid did not use shared rules");
    const string source = "BaseMod.Client.WaterBlock";
    using (var context = factory.CreateDbContext())
    {
        var left = new Chunk { X = 0, Y = 0, Z = 0 };
        var right = new Chunk { X = 1, Y = 0, Z = 0 };
        for (int x = 14; x <= 17; x++)
        {
            var chunk = x < 16 ? left : right;
            byte localX = (byte)(x % WorldSettings.ChunkSize);
            chunk.Blocks.Add(new Block { X = localX, Y = 0, Z = 8, Type = "Probe.Stone", Surface = false });
            chunk.Blocks.Add(new Block { X = localX, Y = 1, Z = 7, Type = "Probe.Stone", Surface = false });
            chunk.Blocks.Add(new Block { X = localX, Y = 1, Z = 9, Type = "Probe.Stone", Surface = false });
        }
        left.Blocks.Add(new Block { X = 13, Y = 1, Z = 8, Type = "Probe.Stone" });
        right.Blocks.Add(new Block { X = 2, Y = 1, Z = 8, Type = "Probe.Stone" });
        left.Blocks.Add(new Block { X = 15, Y = 2, Z = 8, Type = source, Surface = true, Opaque = false });
        context.Chunks.AddRange(left, right);
        context.SaveChanges();
    }

    var active = new HashSet<(int, int, int)> { (0, 0, 0) };
    var updates = new List<BlockInteractionUpdate>();
    var geometry = new WorldGeometry(factory, new EmptyWorld(), registry);
    var simulation = new FluidSimulation(factory, registry, active.Contains, geometry.Invalidate,
        (_, update) => updates.Add(update));
    using (var context = factory.CreateDbContext())
    {
        var syrupChunk = new Chunk { X = 40, Y = 0, Z = 0 };
        for (byte x = 0; x < 16; x++)
        for (byte z = 0; z < 16; z++)
            syrupChunk.Blocks.Add(new Block { X = x, Y = 0, Z = z, Type = "Probe.Stone", Surface = true });
        syrupChunk.Blocks.Add(new Block { X = 8, Y = 1, Z = 8, Type = syrup.BlockType, Surface = true, Opaque = false });
        context.Chunks.Add(syrupChunk);
        context.SaveChanges();
    }
    active.Add((40, 0, 0));
    simulation.ActivateChunk(40, 0, 0);
    for (int i = 0; i < 30; i++) simulation.Tick();
    using (var context = factory.CreateDbContext())
        Check(context.Blocks.Any(block => block.Type == "Probe.Client.SyrupFlow1"),
            "reflected mod fluid did not spread");
    active.Remove((40, 0, 0));
    simulation.ActivateChunk(0, 0, 0);
    for (int i = 0; i < 30; i++) simulation.Tick();
    using (var context = factory.CreateDbContext())
    {
        int right = context.Chunks.Single(chunk => chunk.X == 1).Id;
        Check(!context.Blocks.Any(block => EF.Property<int?>(block, "ChunkId") == right &&
            block.Type.StartsWith("BaseMod.Client.Water")), "flow entered inactive chunk");
        Check(context.Blocks.Any(block => block.X == 15 && block.Y == 1 && block.Z == 8 &&
            block.Type == "BaseMod.Client.WaterFlow1Block"), "water did not fall");
        Check(context.Blocks.Any(block => block.X == 15 && block.Y == 0 && block.Z == 8 && block.Surface),
            "solid face next to water hidden from snapshots");
    }
    Check(!geometry.Collides(new Vector3(15, 1, 8)) && geometry.IntersectsFluid(new Vector3(15, 1, 8)),
        "water collision or swimming detection");
    Check(updates.Any(update => update.Type == "BaseMod.Client.WaterFlow1Block"), "flow was not broadcast");

    active.Add((1, 0, 0));
    simulation.ActivateChunk(1, 0, 0);
    for (int i = 0; i < 30; i++) simulation.Tick();
    using (var context = factory.CreateDbContext())
    {
        int right = context.Chunks.Single(chunk => chunk.X == 1).Id;
        Check(context.Blocks.Any(block => EF.Property<int?>(block, "ChunkId") == right &&
            block.X == 0 && block.Y == 1 && block.Z == 8 &&
            block.Type == "BaseMod.Client.WaterFlow2Block"), "cross-chunk flow did not resume");
        Check(context.Chunks.Count() == 3, "simulation generated extra chunks");
        context.Blocks.Remove(context.Blocks.Single(block => block.Type == source));
        context.SaveChanges();
    }

    // A restarted simulator must recover from the persisted flow, even after its source was removed.
    simulation = new FluidSimulation(factory, registry, active.Contains, geometry.Invalidate,
        (_, update) => updates.Add(update));
    simulation.ActivateChunk(0, 0, 0);
    simulation.ActivateChunk(1, 0, 0);
    for (int i = 0; i < 100; i++) simulation.Tick();
    using (var context = factory.CreateDbContext())
        Check(!context.Blocks.Any(block => block.Type.StartsWith("BaseMod.Client.Water")), "orphaned water did not drain");
    Check(updates.Any(update => update.Health == 0 && update.Type == ""), "drain was not broadcast");
    Check(!geometry.IntersectsFluid(new Vector3(15, 1, 8)), "water removal did not invalidate geometry");

    using (var context = factory.CreateDbContext())
    {
        for (int cx = 10; cx <= 11; cx++)
        for (int cz = 10; cz <= 11; cz++)
        {
            var lake = new Chunk { X = cx, Y = 0, Z = cz };
            for (byte x = 0; x < 16; x++)
            for (byte z = 0; z < 16; z++)
            {
                lake.Blocks.Add(new Block { X = x, Y = 0, Z = z, Type = "Probe.Stone", Surface = true });
                for (byte y = 1; y <= 6; y++)
                    lake.Blocks.Add(new Block { X = x, Y = y, Z = z, Type = source, Surface = true, Opaque = false });
            }
            context.Chunks.Add(lake);
            active.Add((cx, 0, cz));
        }
        context.SaveChanges();
    }
    simulation = new FluidSimulation(factory, registry, active.Contains, geometry.Invalidate,
        (_, update) => updates.Add(update));
    var activation = Stopwatch.StartNew();
    for (int cx = 10; cx <= 11; cx++)
    for (int cz = 10; cz <= 11; cz++)
        simulation.ActivateChunk(cx, 0, cz);
    activation.Stop();
    var pending = (Queue<(int x, int y, int z)>)typeof(FluidSimulation)
        .GetField("queue", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(simulation)!;
    Check(pending.Count == 0, $"Still lake scheduled {pending.Count} unnecessary cells");
    Console.WriteLine($"Four dense lake chunk activations: {activation.Elapsed.TotalMilliseconds:F1} ms");
    using (var context = factory.CreateDbContext())
    {
        int lakeId = context.Chunks.Single(chunk => chunk.X == 10 && chunk.Y == 0 && chunk.Z == 10).Id;
        context.Blocks.Remove(context.Blocks.Single(block => EF.Property<int?>(block, "ChunkId") == lakeId &&
            block.X == 8 && block.Y == 0 && block.Z == 8));
        context.SaveChanges();
    }
    // Reloading also discovers an interruption after a block edit but before the next tick.
    simulation.ActivateChunk(10, 0, 10);
    for (int i = 0; i < 10; i++) simulation.Tick();
    using (var context = factory.CreateDbContext())
    {
        int lakeId = context.Chunks.Single(chunk => chunk.X == 10 && chunk.Y == 0 && chunk.Z == 10).Id;
        Check(context.Blocks.Any(block => EF.Property<int?>(block, "ChunkId") == lakeId &&
            block.X == 8 && block.Y == 0 && block.Z == 8 && block.Type == "BaseMod.Client.WaterFlow1Block"),
            "lake did not flow into an excavated block after reload");
        var floor = context.Blocks.Where(block => EF.Property<int?>(block, "ChunkId") == lakeId &&
            block.X >= 1 && block.X <= 8 && block.Z >= 2 && block.Z <= 5 && block.Y == 0).ToArray();
        Check(floor.Length == 32, "lake load test floor");
        context.Blocks.RemoveRange(floor);
        context.SaveChanges();
    }
    for (int x = 1; x <= 8; x++)
    for (int z = 2; z <= 5; z++)
        simulation.BlockChanged((160 + x, 0, 160 + z), true);
    var tickTimes = new List<double>();
    for (int i = 0; i < 100 && pending.Count > 0; i++)
    {
        var timer = Stopwatch.StartNew();
        simulation.Tick();
        tickTimes.Add(timer.Elapsed.TotalMilliseconds);
    }
    Check(pending.Count == 0 && tickTimes.Count > 0, "lake flow did not settle");
    Console.WriteLine($"32 lake openings: {tickTimes.Count} ticks, max {tickTimes.Max():F1} ms");
    using (var context = factory.CreateDbContext())
    {
        int lakeId = context.Chunks.Single(chunk => chunk.X == 10 && chunk.Y == 0 && chunk.Z == 10).Id;
        Check(context.Blocks.Count(block => EF.Property<int?>(block, "ChunkId") == lakeId &&
            block.X >= 1 && block.X <= 8 && block.Z >= 2 && block.Z <= 5 && block.Y == 0 &&
            block.Type == "BaseMod.Client.WaterFlow1Block") == 32, "not all lake openings filled");
    }

    using (var context = factory.CreateDbContext())
    {
        context.Chunks.Add(new Chunk { X = -3, Y = 0, Z = 0, Blocks =
            [new Block { X = 15, Y = 0, Z = 8, Type = "Probe.Stone", Surface = true }] });
        context.Chunks.Add(new Chunk { X = -2, Y = 0, Z = 0, Blocks =
            [new Block { X = 0, Y = 0, Z = 8, Type = "Probe.Stone", Surface = true },
             new Block { X = 0, Y = 1, Z = 8, Type = source, Surface = true, Opaque = false }] });
        context.SaveChanges();
    }
    active.Add((-3, 0, 0));
    simulation.ActivateChunk(-3, 0, 0);
    for (int i = 0; i < 4; i++) simulation.Tick();
    using (var context = factory.CreateDbContext())
    {
        int leftId = context.Chunks.Single(chunk => chunk.X == -3 && chunk.Y == 0 && chunk.Z == 0).Id;
        Check(!context.Blocks.Any(block => EF.Property<int?>(block, "ChunkId") == leftId &&
            block.X == 15 && block.Y == 1 && block.Z == 8),
            "inactive source flowed into the loaded chunk");
    }
    active.Add((-2, 0, 0));
    simulation.ActivateChunk(-2, 0, 0);
    for (int i = 0; i < 20; i++) simulation.Tick();
    using (var context = factory.CreateDbContext())
    {
        int leftId = context.Chunks.Single(chunk => chunk.X == -3 && chunk.Y == 0 && chunk.Z == 0).Id;
        Check(context.Blocks.Any(block => EF.Property<int?>(block, "ChunkId") == leftId &&
            block.X == 15 && block.Y == 1 && block.Z == 8 && block.Type == "BaseMod.Client.WaterFlow1Block"),
            "newly loaded source did not flow into an already active chunk");
    }

    Player player;
    int interactionChunkId;
    using (var context = factory.CreateDbContext())
    {
        player = new Player { Username = "water-tester" };
        context.Players.Add(player);
        context.Chunks.Add(new Chunk { X = 0, Y = 0, Z = -1, Blocks =
            [new Block { X = 0, Y = 2, Z = 13, Type = "Probe.Stone", Surface = true }] });
        context.SaveChanges();
        interactionChunkId = context.Chunks.Single(chunk => chunk.X == 0 && chunk.Y == 0 && chunk.Z == -1).Id;
    }
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    using var peer = new TcpClient();
    peer.Connect((IPEndPoint)listener.LocalEndpoint);
    using var socket = listener.AcceptTcpClient();
    var networkPlayer = new NetworkPlayer(socket) { Player = player, HasTransform = true, Transform = new PlayerTransformData() };
    Server.Players.TryAdd(networkPlayer, 0);
    var inventory = new InventoryService(factory, geometry, registry);
    var interactions = new BlockInteractionService(factory, new EmptyWorld(), inventory, registry, geometry.Invalidate);
    try
    {
        interactions.StartFlow();
        interactions.ChunkSent(networkPlayer, 0, 0, -1);
        Check(inventory.SetSlot(player.Id, 0, new InventorySlot(water.ItemId, 1)), "could not grant water");
        var place = new BlockInteractionRequest(BlockInteractionProtocol.Place, 0, 2, -3, 5, 0);
        interactions.HandlePacket(networkPlayer, new(BlockInteractionProtocol.RequestCode, BlockInteractionProtocol.WriteRequest(place)));
        var deadline = Stopwatch.StartNew();
        bool flowing = false;
        while (deadline.Elapsed < TimeSpan.FromSeconds(10) && !flowing)
        {
            Thread.Sleep(100);
            using var context = factory.CreateDbContext();
            flowing = context.Blocks.Any(block => EF.Property<int?>(block, "ChunkId") == interactionChunkId &&
                block.X == 0 && block.Y == 1 && block.Z == 14 &&
                block.Type == "BaseMod.Client.WaterFlow1Block");
        }
        Check(flowing, "placed source did not flow on the server timer");
        using (var context = factory.CreateDbContext())
        {
            var placed = context.Blocks.Single(block => EF.Property<int?>(block, "ChunkId") == interactionChunkId &&
                block.Type == source);
            Check(placed.X == 0 && placed.Y == 2 && placed.Z == 14 && !placed.Opaque,
                "source was not placed correctly");
            placed.Health = 1;
            context.SaveChanges();
        }
        var mine = new BlockInteractionRequest(BlockInteractionProtocol.Mine, 0, 2, -2, 5, 0);
        interactions.HandlePacket(networkPlayer, new(BlockInteractionProtocol.RequestCode, BlockInteractionProtocol.WriteRequest(mine)));
        using (var context = factory.CreateDbContext())
        {
            Check(context.Blocks.Any(block => EF.Property<int?>(block, "ChunkId") == interactionChunkId &&
                block.Type == source && block.Health == 1), "water source was mined");
            var stone = context.Blocks.Single(block => EF.Property<int?>(block, "ChunkId") == interactionChunkId &&
                block.X == 0 && block.Y == 2 && block.Z == 13);
            stone.Health = 2;
            context.SaveChanges();
        }
        var mineThroughWater = new BlockInteractionRequest(BlockInteractionProtocol.Mine, 0, 2, -3, 5, 0);
        interactions.HandlePacket(networkPlayer, new(BlockInteractionProtocol.RequestCode, BlockInteractionProtocol.WriteRequest(mineThroughWater)));
        using (var context = factory.CreateDbContext())
            Check(context.Blocks.Any(block => EF.Property<int?>(block, "ChunkId") == interactionChunkId &&
                block.X == 0 && block.Y == 2 && block.Z == 13 && block.Health == 1),
                "server did not mine the block behind water");
        Check(inventory.SetSlot(player.Id, 0, new InventorySlot("base:stone", 1)), "could not grant stone");
        interactions.HandlePacket(networkPlayer, new(BlockInteractionProtocol.RequestCode, BlockInteractionProtocol.WriteRequest(place)));
        using (var context = factory.CreateDbContext())
            Check(context.Blocks.Any(block => EF.Property<int?>(block, "ChunkId") == interactionChunkId &&
                block.X == 0 && block.Y == 2 && block.Z == 14 && block.Type == "BaseMod.Client.StoneBlock"),
                "placing into water did not replace the source");
        deadline.Restart();
        bool drained = false;
        while (deadline.Elapsed < TimeSpan.FromSeconds(10) && !drained)
        {
            Thread.Sleep(100);
            using var context = factory.CreateDbContext();
            drained = !context.Blocks.Any(block => EF.Property<int?>(block, "ChunkId") == interactionChunkId &&
                block.Type.StartsWith("BaseMod.Client.Water"));
        }
        Check(drained, "replacing a source did not drain its flow");

        using (var context = factory.CreateDbContext())
        {
            var floor = context.Blocks.Single(block => EF.Property<int?>(block, "ChunkId") == interactionChunkId &&
                block.X == 0 && block.Y == 2 && block.Z == 13);
            floor.Health = 1;
            context.Blocks.Remove(context.Blocks.Single(block => EF.Property<int?>(block, "ChunkId") == interactionChunkId &&
                block.X == 0 && block.Y == 2 && block.Z == 14));
            var naturalSource = new Block { X = 0, Y = 3, Z = 13, Type = source, Surface = true, Opaque = false };
            context.Blocks.Add(naturalSource);
            context.Entry(naturalSource).Property("ChunkId").CurrentValue = interactionChunkId;
            context.SaveChanges();
        }
        var mineFloor = new BlockInteractionRequest(BlockInteractionProtocol.Mine, 0, 2, -3, 5, 0);
        Thread.Sleep(200);
        interactions.HandlePacket(networkPlayer, new(BlockInteractionProtocol.RequestCode, BlockInteractionProtocol.WriteRequest(mineFloor)));
        deadline.Restart();
        bool filled = false;
        while (deadline.Elapsed < TimeSpan.FromSeconds(10) && !filled)
        {
            Thread.Sleep(100);
            using var context = factory.CreateDbContext();
            filled = context.Blocks.Any(block => EF.Property<int?>(block, "ChunkId") == interactionChunkId &&
                block.X == 0 && block.Y == 2 && block.Z == 13 && block.Type == "BaseMod.Client.WaterFlow1Block");
        }
        Check(filled, "mining beside an unqueued source did not trigger flow");

        using (var context = factory.CreateDbContext())
        {
            var chunk = context.Chunks.Single(value => value.Id == interactionChunkId);
            chunk.Blocks.Add(new Block { X = 15, Y = 4, Z = 5, Type = "BaseMod.Client.LeavesBlock", Surface = false });
            chunk.Blocks.Add(new Block { X = 14, Y = 4, Z = 5, Type = "BaseMod.Client.LogBlock", Surface = false });
            context.Chunks.Add(new Chunk { X = 1, Y = 0, Z = -1, Blocks =
                [new Block { X = 0, Y = 4, Z = 5, Type = "Probe.Stone", Surface = false }] });
            context.SaveChanges();
        }
        var requests = new ChunkRequestService(factory, new EmptyWorld(), interactions, registry);
        peer.GetStream().ReadTimeout = 10000;
        ChunkData Snapshot(int x)
        {
            Check(requests.TryQueue(networkPlayer, new ChunkRequestData { X = x, Y = 0, Z = -1 }), "chunk request rejected");
            while (true)
            {
                var packet = peer.GetStream().HandlePacket() ?? throw new Exception("chunk snapshot missing");
                if (packet.Code != 1) continue;
                var data = packet.AsType<ChunkData>();
                if (data.X == x && data.Y == 0 && data.Z == -1) return data;
            }
        }
        var leftSnapshot = Snapshot(0);
        Check(leftSnapshot.Blocks.Any(block => block.X == 15 && block.Y == 4 && block.Z == 5 &&
                leftSnapshot.TypeSet[block.T] == "BaseMod.Client.LeavesBlock") &&
            leftSnapshot.Blocks.Any(block => block.X == 14 && block.Y == 4 && block.Z == 5 &&
                leftSnapshot.TypeSet[block.T] == "BaseMod.Client.LogBlock"),
            "old save snapshot omitted leaves or the log behind them");
        var rightSnapshot = Snapshot(1);
        Check(rightSnapshot.Blocks.Any(block => block.X == 0 && block.Y == 4 && block.Z == 5 &&
            rightSnapshot.TypeSet[block.T] == "Probe.Stone"), "old save snapshot omitted block behind leaves across chunk boundary");
    }
    finally
    {
        interactions.StopFlow();
        Server.Players.TryRemove(networkPlayer, out _);
    }
    Console.WriteLine("water flow probe passed");
}
finally
{
    foreach (string suffix in new[] { "", "-wal", "-shm" })
        if (File.Exists(database + suffix)) File.Delete(database + suffix);
}

sealed class EmptyWorld : WorldGen
{
    public override List<Block> GetChunkBlocks(int x, int y, int z) => [];
}

public sealed class ProbeFluid : ModFluid
{
    public override string BlockType => "Probe.Client.Syrup";
    public override IReadOnlyList<string> FlowBlockTypes { get; } =
        ["Probe.Client.SyrupFlow1", "Probe.Client.SyrupFlow2", "Probe.Client.SyrupFlow3"];
}
