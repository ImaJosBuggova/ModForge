using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server;
using ModForge.Server.Model;

var database = Path.GetFullPath("tests/BlockPlacementProbe/probe.db");
if (File.Exists(database)) throw new Exception($"Probe database already exists: {database}");
try
{
    var factory = new DbFactory(database);
    Player player;
    using (var context = factory.CreateDbContext())
    {
        player = new Player { Username = "tester" };
        context.Players.Add(player);
        var chunk = new Chunk { X = 0, Y = 0, Z = -1 };
        for (byte x = 0; x < 16; x++)
        for (byte y = 0; y < 16; y++)
        for (byte z = 0; z < 16; z++)
            if (x != 0 || y != 2 || z < 14)
                chunk.Blocks.Add(new Block { X = x, Y = y, Z = z, Type = "Probe.Block", Surface = true });
        context.Chunks.Add(chunk);
        context.SaveChanges();
    }

    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    using var client = new TcpClient();
    client.Connect((IPEndPoint)listener.LocalEndpoint);
    using var socket = listener.AcceptTcpClient();
    var connection = new NetworkPlayer(socket) { Player = player, HasTransform = true, Transform = new PlayerTransformData() };
    Server.Players.TryAdd(connection, 0);
    using var observerClient = new TcpClient();
    observerClient.Connect((IPEndPoint)listener.LocalEndpoint);
    observerClient.GetStream().ReadTimeout = 2000;
    using var observerSocket = listener.AcceptTcpClient();
    var observer = new NetworkPlayer(observerSocket);
    Server.Players.TryAdd(observer, 0);
    var world = new EmptyWorld();
    var inventory = new InventoryService(factory, new WorldGeometry(factory, world));
    var registry = BlockRegistry.Create([]);
    registry.Register(new BlockDefinition("probe:block", "Probe.Placed", 7, false));
    int invalidations = 0;
    var service = new BlockInteractionService(factory, world, inventory, registry, (_, _, _) => invalidations++);
    service.ChunkSent(connection, 0, 0, -1);
    service.ChunkSent(observer, 0, 0, -1);
    if (!inventory.SetSlot(player.Id, 5, new InventorySlot("probe:block", 20))) throw new Exception("Grant failed");
    var request = new BlockInteractionRequest(BlockInteractionProtocol.Place, 0, 2, -3, 5, 5);
    NetworkPacket Packet(BlockInteractionRequest value) => new(BlockInteractionProtocol.RequestCode, BlockInteractionProtocol.WriteRequest(value));
    service.HandlePacket(connection, Packet(request with { Face = 4 }));
    service.HandlePacket(connection, Packet(request with { Slot = 4 }));
    if (invalidations != 0) throw new Exception("Invalid placement accepted");
    var packet = Packet(request);
    var samples = new List<double>();
    using var counter = new SqlCounter();
    for (int i = 0; i < 10; i++)
    {
        counter.Start();
        var watch = Stopwatch.StartNew();
        service.HandlePacket(connection, packet);
        samples.Add(watch.Elapsed.TotalMilliseconds);
        counter.Stop();
        if (counter.BlockQueries != 1) throw new Exception($"Expected one block query, got {counter.BlockQueries}");
        using var context = factory.CreateDbContext();
        if (i == 0)
        {
            var placed = context.Blocks.AsNoTracking().Single(block =>
                block.X == 0 && block.Y == 2 && block.Z == 14);
            int chunkId = context.Chunks.Single().Id;
            if (placed.Type != "Probe.Placed" || placed.Health != 7 || !placed.Surface || placed.Opaque ||
                !context.Blocks.Any(block => block.Id == placed.Id && EF.Property<int?>(block, "ChunkId") == chunkId))
                throw new Exception("Incorrect placement persistence");
            if (!BlockInteractionProtocol.TryReadUpdate(observerClient.GetStream().HandlePacket()!.Data, out var update) ||
                update!.X != 0 || update.Y != 2 || update.Z != -2 || update.Type != "Probe.Placed" || update.Health != 7)
                throw new Exception("Observer did not receive placement");
            service.HandlePacket(connection, packet);
            if (invalidations != 1) throw new Exception("Occupied placement accepted");
        }
        int deleted = context.Database.ExecuteSqlRaw(
            "DELETE FROM Blocks WHERE X = 0 AND Y = 2 AND Z = 14 AND Type = 'Probe.Placed'");
        if (deleted != 1) throw new Exception("Placement failed");
    }
    using (var context = factory.CreateDbContext())
    {
        var remaining = context.Database.SqlQueryRaw<long>(
            "SELECT Count AS Value FROM InventorySlots WHERE PlayerId = {0} AND Slot = 5", player.Id).Single();
        if (remaining != 10) throw new Exception("Inventory decrement failed");
        int sourceId = context.Chunks.Single().Id;
        context.Database.ExecuteSqlRaw(
            "INSERT INTO Blocks (X, Y, Z, Type, Health, Surface, Opaque, ChunkId) VALUES (0, 2, 15, 'Probe.Block', 20, 1, 1, {0})", sourceId);
        context.Chunks.Add(new Chunk { X = 0, Y = 0, Z = 0 });
        context.SaveChanges();
    }
    service.ChunkSent(connection, 0, 0, 0);
    connection.Transform = new PlayerTransformData { PositionZ = 2 };
    counter.Start();
    service.HandlePacket(connection, Packet(request with { Z = -1 }));
    counter.Stop();
    if (counter.BlockQueries != 2) throw new Exception($"Expected two chunk block queries, got {counter.BlockQueries}");
    using (var context = factory.CreateDbContext())
    {
        int destinationId = context.Chunks.Single(chunk => chunk.Z == 0).Id;
        if (!context.Blocks.Any(block => block.X == 0 && block.Y == 2 && block.Z == 0 &&
            block.Type == "Probe.Placed" && EF.Property<int?>(block, "ChunkId") == destinationId))
            throw new Exception("Cross-chunk placement failed");
        context.Chunks.Add(new Chunk { X = 2, Y = 0, Z = -2, Blocks = [
            new Block { X = 4, Y = 2, Z = 11, Type = "Probe.Block", Surface = true }
        ] });
        context.SaveChanges();
    }
    service.ChunkSent(connection, 2, 0, -2);
    connection.Transform = new PlayerTransformData { PositionX = 33, PositionZ = -18, RotationY = -MathF.PI / 4 };
    var diagonal = request with { X = 36, Z = -21, Face = 0 };
    counter.Start();
    service.HandlePacket(connection, Packet(diagonal with { Face = 5 }));
    counter.Stop();
    if (counter.BlockQueries != 1 || invalidations != 11) throw new Exception("Diagonal wrong-face validation failed");
    counter.Start();
    service.HandlePacket(connection, Packet(diagonal));
    counter.Stop();
    if (counter.BlockQueries != 1 || invalidations != 12) throw new Exception("Diagonal placement or query count failed");
    using (var context = factory.CreateDbContext())
    {
        int diagonalId = context.Chunks.Single(chunk => chunk.X == 2 && chunk.Z == -2).Id;
        if (!context.Blocks.Any(block => block.X == 3 && block.Y == 2 && block.Z == 11 &&
            block.Type == "Probe.Placed" && EF.Property<int?>(block, "ChunkId") == diagonalId))
            throw new Exception("Diagonal placement persisted at the wrong face");
    }
    Server.Players.TryRemove(connection, out _);
    Server.Players.TryRemove(observer, out _);
    if (invalidations != 12) throw new Exception("Geometry invalidation failed");
    Console.WriteLine($"Dense-chunk placement median: {samples.Skip(1).Order().ElementAt(4):F1} ms");
    Console.WriteLine("block placement probe passed");
}
finally
{
    File.Delete(database);
    File.Delete(database + "-shm");
    File.Delete(database + "-wal");
}

sealed class EmptyWorld : WorldGen
{
    public override List<Block> GetChunkBlocks(int x, int y, int z) => [];
}

sealed class SqlCounter : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
{
    private readonly IDisposable listeners;
    private IDisposable? commands;
    private bool enabled;
    public int BlockQueries { get; private set; }

    public SqlCounter() => listeners = DiagnosticListener.AllListeners.Subscribe(this);
    public void Start() { BlockQueries = 0; enabled = true; }
    public void Stop() => enabled = false;
    void IObserver<DiagnosticListener>.OnNext(DiagnosticListener listener)
    {
        if (listener.Name == "Microsoft.EntityFrameworkCore") commands = listener.Subscribe(this);
    }
    void IObserver<KeyValuePair<string, object?>>.OnNext(KeyValuePair<string, object?> entry)
    {
        if (enabled && entry.Value is CommandExecutedEventData command &&
            command.Command.CommandText.Contains("FROM \"Blocks\"", StringComparison.Ordinal))
            BlockQueries++;
    }
    public void OnCompleted() { }
    public void OnError(Exception error) => throw error;
    public void Dispose() { commands?.Dispose(); listeners.Dispose(); }
}
