using System.Net;
using System.Net.Sockets;
using System.Buffers.Binary;
using Microsoft.EntityFrameworkCore;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server;
using ModForge.Server.Model;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

Check(ChunkView.LodCellSize(10, 20) == 1 && ChunkView.LodCellSize(11, 20) == 2 &&
    ChunkView.LodCellSize(16, 20) == 4 &&
    ChunkView.LodCellSize(20, 20) == 4 && ChunkView.LodCellSize(6, 12) == 1 &&
    ChunkView.LodCellSize(7, 12) == 2 && ChunkView.LodCellSize(3, 2) == 1,
    "shared LOD distance mapping is incorrect");
Check(ChunkView.LodCellSizeWithHysteresis(10, 20, 1) == 1 &&
    ChunkView.LodCellSizeWithHysteresis(12, 20, 1) == 1 &&
    ChunkView.LodCellSizeWithHysteresis(14, 20, 2) == 2 &&
    ChunkView.LodCellSizeWithHysteresis(18, 20, 2) == 4,
    "LOD hysteresis did not delay outward downgrades");
var representative = new ChunkData
{
    Size = 16, TypeSet = ["Probe.Hidden", "Probe.Surface"],
    Blocks = [new BlockData { X = 0, Surface = false }, new BlockData { X = 1, T = 1, Surface = true }]
};
ChunkView.Downsample(representative, 2);
Check(representative.Blocks.Length == 1 && representative.Blocks[0].X == 0 &&
    representative.TypeSet[representative.Blocks[0].T] == "Probe.Surface" && representative.LodCellSize == 2,
    "LOD did not preserve occupancy and prefer the common visible surface type");
var fullDetail = new ChunkData
{
    Size = 16, TypeSet = ["Probe.Surface"],
    Blocks = (from y in Enumerable.Range(0, 16) from z in Enumerable.Range(0, 16) from x in Enumerable.Range(0, 16)
        select new BlockData { X = (byte)x, Y = (byte)y, Z = (byte)z }).ToArray()
};
int fullPayload = fullDetail.Serialize().Length;
var coarseDetail = new ChunkData();
coarseDetail.Deserialize(fullDetail.Serialize());
ChunkView.Downsample(coarseDetail, 16);
int coarsePayload = coarseDetail.Serialize().Length;
int fullVertices = 6 * 16 * 16 * 6;
int coarseVertices = 6 * 6;
Check(coarseDetail.Blocks.Length == 1 && coarsePayload < fullPayload && coarseVertices < fullVertices,
    "16-cell LOD did not reduce a full solid chunk");
Console.WriteLine($"LOD16 payload {fullPayload}->{coarsePayload} bytes ({100.0 * (1 - coarsePayload / (double)fullPayload):F1}% less), vertices {fullVertices}->{coarseVertices} ({100.0 * (1 - coarseVertices / (double)fullVertices):F1}% less)");

if (args.Contains("--benchmark"))
{
    StreamingBenchmark.Run();
    return;
}
if (args.Contains("--depth"))
{
    DepthProbe.Run();
    return;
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
    Check(requests.TryQueue(networkPlayer, new ChunkRequestData { X = 0, Y = 0, Z = 0 }), "request rejected");
    Check(SpinWait.SpinUntil(() => interactions.HasSentChunk(networkPlayer, 0, 0, 0), 15000),
        "empty chunk was not registered");
    Check(!peer.GetStream().DataAvailable, "empty chunk was sent");
    Check(generator.Calls == 1, "same chunk was generated more than once");
    using (var context = factory.CreateDbContext())
    {
        var chunk = context.Chunks.Single(value => value.X == 0 && value.Y == 0 && value.Z == 0);
        Check(!context.Blocks.Any(), "empty chunk was not saved empty");
        chunk.Blocks.Add(new Block { X = 2, Y = 2, Z = 2, Type = "Probe.Visible", Surface = true, Health = 7 });
        chunk.Blocks.Add(new Block { X = 3, Y = 2, Z = 2, Type = "Probe.Hidden", Surface = false });
        context.SaveChanges();
    }
    Check(requests.TryQueue(networkPlayer, new ChunkRequestData { X = 0, Y = 0, Z = 0 }), "request rejected");
    var changed = ReadSnapshot();
    Check(changed.Blocks.Length == 2 && changed.TypeSet.Contains("Probe.Visible") &&
        changed.TypeSet.Contains("Probe.Hidden"), "snapshot omitted the block behind the surface");
    var damagePacket = peer.GetStream().HandlePacket() ?? throw new Exception("damaged block update missing");
    Check(damagePacket.Code == BlockInteractionProtocol.UpdateCode &&
        BlockInteractionProtocol.TryReadUpdate(damagePacket.Data, out var damaged) &&
        damaged != null && damaged.X == 2 && damaged.Y == 2 && damaged.Z == 2 && damaged.Health == 7,
        "snapshot did not preserve damaged block health");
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

    using (var context = factory.CreateDbContext())
    {
        var chunk = context.Chunks.Single(value => value.X == 1 && value.Y == 0 && value.Z == 0);
        chunk.Blocks.Add(new Block { X = 1, Y = 4, Z = 3, Type = "Probe.Damaged", Surface = true, Health = 6 });
        context.SaveChanges();
    }
    Check(requests.TryQueueBatch(networkPlayer, [new ChunkRequestData { X = 0 }, new ChunkRequestData { X = 1 }]),
        "small batch request rejected");
    var bulkPacket = peer.GetStream().HandlePacket() ?? throw new Exception("batch response missing");
    Check(bulkPacket.Code == ChunkBatchProtocol.ResponseCode, "wrong batch response packet");
    Check(ChunkBatchProtocol.TryReadResponse(bulkPacket.Data, out var smallBatch) && smallBatch.Length == 2,
        "small chunks were not sent together");
    var batchBoundary = new ChunkData();
    batchBoundary.Deserialize(smallBatch[0]);
    Check(batchBoundary.X == 0 && batchBoundary.Blocks.Length == 1 &&
        batchBoundary.TypeSet[batchBoundary.Blocks[0].T] == "Probe.Boundary",
        "batch lost a block exposed by a neighboring cutout");
    damagePacket = peer.GetStream().HandlePacket() ?? throw new Exception("batch damage update missing");
    Check(damagePacket.Code == BlockInteractionProtocol.UpdateCode &&
        BlockInteractionProtocol.TryReadUpdate(damagePacket.Data, out damaged) &&
        damaged != null && damaged.X == 17 && damaged.Y == 4 && damaged.Z == 3 && damaged.Health == 6,
        "batch lost damaged surface block health");

    using (var context = factory.CreateDbContext())
    {
        for (int x = 2; x < 6; x++)
        {
            var chunk = new Chunk { X = x, Y = 0, Z = 0 };
            for (int i = 0; i < 4096; i++)
                chunk.Blocks.Add(new Block { X = (byte)(i % 16), Y = (byte)(i / 256),
                    Z = (byte)(i / 16 % 16), Type = "Probe.Surface", Surface = true, Health = 20 });
            context.Chunks.Add(chunk);
        }
        context.SaveChanges();
    }
    var batch = Enumerable.Range(2, 4).Select(x => new ChunkRequestData { X = x }).ToArray();
    Check(requests.TryQueueBatch(networkPlayer, batch), "batch request rejected");
    int total = 0, responsePackets = 0;
    while (total < batch.Length)
    {
        var packet = peer.GetStream().HandlePacket() ?? throw new Exception("batch snapshot missing");
        if (packet.Code != ChunkBatchProtocol.ResponseCode) continue;
        responsePackets++;
        Check(ChunkBatchProtocol.TryReadResponse(packet.Data, out var snapshots), "invalid batch response");
        foreach (var snapshot in snapshots)
        {
            var data = new ChunkData();
            data.Deserialize(snapshot);
            Check(data.X is >= 2 and < 6 && data.Blocks.Length == 4096 &&
                data.TypeSet[data.Blocks[0].T] == "Probe.Surface", "incorrect bulk surface snapshot");
            total++;
        }
    }
    Check(responsePackets == 2, $"oversized batch was not split: {responsePackets} packets");
    Check(!ChunkBatchProtocol.TryReadRequest([2, 0], out _), "truncated batch request accepted");
    Check(!ChunkBatchProtocol.TryReadResponse([1, 1, 0, 0, 0], out _), "truncated batch response accepted");
    var maxEmpty = Enumerable.Range(0, ChunkBatchProtocol.MaxEmptyChunks)
        .Select(i => (x: i - 3000, y: -i, z: int.MaxValue - i)).ToArray();
    var emptyBytes = ChunkBatchProtocol.WriteEmptyChunks(maxEmpty);
    Check(emptyBytes.Length <= ushort.MaxValue &&
        ChunkBatchProtocol.TryReadEmptyChunks(emptyBytes, out var decodedEmpty) &&
        decodedEmpty.SequenceEqual(maxEmpty), "maximum empty coordinate packet did not round-trip");
    Check(!ChunkBatchProtocol.TryReadEmptyChunks([], out _) &&
        !ChunkBatchProtocol.TryReadEmptyChunks([1, 2, 3], out _) &&
        !ChunkBatchProtocol.TryReadEmptyChunks(new byte[ushort.MaxValue + 1], out _),
        "invalid empty coordinate packet accepted");
    Check(!requests.TryQueueBatch(networkPlayer, new[] { new ChunkRequestData { X = int.MaxValue } }),
        "out-of-range batch request accepted");

    using var areaPeer = new TcpClient();
    areaPeer.Connect((IPEndPoint)listener.LocalEndpoint);
    using var areaSocket = listener.AcceptTcpClient();
    var areaPlayer = new NetworkPlayer(areaSocket)
        { Player = player, HasTransform = true, Transform = new PlayerTransformData() };
    Server.Players.TryAdd(areaPlayer, 0);
    areaPeer.GetStream().ReadTimeout = 30000;
    var streamingTime = System.Diagnostics.Stopwatch.StartNew();
    generator.PauseChunk = (2, 2, 2);
    requests.QueueArea(areaPlayer, 42, 0, 0, 0, 2);
    try
    {
        Check(generator.FarChunkReached.Wait(TimeSpan.FromSeconds(15)), "area did not reach far chunk");
        Check(interactions.HasSentChunk(areaPlayer, 0, 1, 0), "empty chunk was not subscribed while area loads");
        using var context = factory.CreateDbContext();
        var chunk = context.Chunks.Single(value => value.X == 0 && value.Y == 1 && value.Z == 0);
        chunk.Blocks.Add(new Block { X = 1, Y = 1, Z = 1, Type = "Probe.Late", Surface = true, Health = 20 });
        context.SaveChanges();
        typeof(BlockInteractionService).GetMethod("Broadcast", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
            [typeof((int, int, int)), typeof(BlockInteractionUpdate)])!
            .Invoke(interactions, [(0, 1, 0), new BlockInteractionUpdate(1, 17, 1, "Probe.Late", 20)]);
    }
    finally
    {
        generator.ResumeFarChunk.Set();
    }
    var receivedArea = new List<(int x, int y, int z)>();
    bool receivedLateUpdate = false;
    while (true)
    {
        var packet = areaPeer.GetStream().HandlePacket() ?? throw new Exception("area response missing");
        if (packet.Code == ChunkBatchProtocol.AreaCode)
        {
            Check(ChunkBatchProtocol.TryReadAreaResult(packet.Data, out int id, out bool success) && id == 42 && success,
                "incorrect area completion");
            break;
        }
        Check(packet.Code != ChunkBatchProtocol.EmptyChunksCode, "empty area coordinates were sent");
        if (packet.Code == BlockInteractionProtocol.UpdateCode)
        {
            Check(BlockInteractionProtocol.TryReadUpdate(packet.Data, out var value) && value != null,
                "invalid block update");
            if (value!.X == 1 && value.Y == 17 && value.Z == 1 && value.Type == "Probe.Late")
                receivedLateUpdate = true;
            continue;
        }
        if (packet.Code != ChunkBatchProtocol.ResponseCode) continue;
        Check(ChunkBatchProtocol.TryReadResponse(packet.Data, out var areaSnapshots) &&
            areaSnapshots.Length <= ChunkBatchProtocol.MaxChunks, "invalid area response batch");
        if (receivedArea.Count == 0)
            Check(areaSnapshots.Length == 1, "nearest chunk was delayed by the rest of the batch");
        foreach (var snapshot in areaSnapshots)
        {
            var data = new ChunkData();
            data.Deserialize(snapshot);
            Check(data.Blocks.Length > 0, "empty area chunk was sent as a full snapshot");
            receivedArea.Add((data.X, data.Y, data.Z));
        }
    }
    Check(receivedArea.Distinct().Count() == receivedArea.Count, "area repeated chunks");
    Check(receivedLateUpdate, "block update to empty chunk was not delivered");
    for (int x = -2; x <= 2; x++)
    for (int y = -2; y <= 2; y++)
    for (int z = -2; z <= 2; z++)
        Check(interactions.HasSentChunk(areaPlayer, x, y, z), "area omitted a subscription");
    Console.WriteLine($"Initial 125-chunk area: {streamingTime.ElapsedMilliseconds} ms");
    requests.QueueArea(areaPlayer, 43, 0, 0, 0, 2);
    var repeatedArea = areaPeer.GetStream().HandlePacket() ?? throw new Exception("repeat area response missing");
    Check(repeatedArea.Code == ChunkBatchProtocol.AreaCode &&
        ChunkBatchProtocol.TryReadAreaResult(repeatedArea.Data, out int repeatId, out bool repeatSuccess) &&
        repeatId == 43 && repeatSuccess,
        "already sent chunks were sent again");
    Check(!ChunkBatchProtocol.TryReadAreaRequest([0], out _, out _, out _, out _, out _),
        "truncated area request accepted");
    Check(!ChunkBatchProtocol.TryReadAreaResult([0, 0, 0, 0, 2], out _, out _) &&
        !ChunkBatchProtocol.TryReadAreaResult([0], out _, out _), "invalid area result accepted");
    interactions.ChunkSent(areaPlayer, 3, 0, 0);
    requests.QueueArea(areaPlayer, 48, 0, 0, 0, 2, 3);
    var retainedArea = areaPeer.GetStream().HandlePacket() ?? throw new Exception("retained area response missing");
    Check(retainedArea.Code == ChunkBatchProtocol.AreaCode &&
        ChunkBatchProtocol.TryReadAreaResult(retainedArea.Data, out int retainedId, out bool retainedSuccess) &&
        retainedId == 48 && retainedSuccess && interactions.HasSentChunk(areaPlayer, 3, 0, 0),
        "initial smaller request discarded a retained outer subscription");
    requests.QueueArea(areaPlayer, 49, 0, 0, 0, 2);
    var shrunkArea = areaPeer.GetStream().HandlePacket() ?? throw new Exception("shrunk area response missing");
    Check(shrunkArea.Code == ChunkBatchProtocol.AreaCode &&
        ChunkBatchProtocol.TryReadAreaResult(shrunkArea.Data, out int shrunkId, out bool shrunkSuccess) &&
        shrunkId == 49 && shrunkSuccess && !interactions.HasSentChunk(areaPlayer, 3, 0, 0),
        "shrinking the area retained an out-of-range subscription");
    requests.QueueArea(areaPlayer, 50, 0, 0, 0, 2, resetSubscriptions: true);
    bool resent = false;
    while (true)
    {
        var packet = areaPeer.GetStream().HandlePacket() ?? throw new Exception("resynchronization response missing");
        if (packet.Code == ChunkBatchProtocol.AreaCode)
        {
            Check(ChunkBatchProtocol.TryReadAreaResult(packet.Data, out int id, out bool success) && id == 50 && success,
                "resynchronization failed");
            break;
        }
        if (packet.Code == ChunkBatchProtocol.ResponseCode)
        {
            Check(ChunkBatchProtocol.TryReadResponse(packet.Data, out var snapshots), "invalid resynchronization snapshot");
            resent |= snapshots.Length > 0;
        }
    }
    Check(resent, "resynchronization did not resend existing snapshots");
    requests.QueueArea(areaPlayer, 47, 21, 0, 0, 2);
    var failedArea = areaPeer.GetStream().HandlePacket() ?? throw new Exception("failed area response missing");
    Check(failedArea.Code == ChunkBatchProtocol.AreaCode &&
        ChunkBatchProtocol.TryReadAreaResult(failedArea.Data, out int failedId, out bool failedSuccess) &&
        failedId == 47 && !failedSuccess, "rejected area was reported as successful");
    Server.Players.TryRemove(areaPlayer, out _);

    using var cancelledPeer = new TcpClient();
    cancelledPeer.Connect((IPEndPoint)listener.LocalEndpoint);
    using var cancelledSocket = listener.AcceptTcpClient();
    var cancelledPlayer = new NetworkPlayer(cancelledSocket)
        { Player = player, HasTransform = true, Transform = new PlayerTransformData() };
    cancelledPeer.GetStream().ReadTimeout = 30000;
    generator.FarChunkReached.Reset();
    generator.ResumeFarChunk.Reset();
    generator.PauseChunk = (3, 3, 3);
    requests.QueueArea(cancelledPlayer, 45, 0, 0, 0, 3);
    try
    {
        Check(generator.FarChunkReached.Wait(TimeSpan.FromSeconds(15)), "old area did not reach far chunk");
        requests.QueueArea(cancelledPlayer, 46, 0, 0, 0, 2);
    }
    finally
    {
        generator.ResumeFarChunk.Set();
    }
    var replacementCoordinates = new HashSet<(int x, int y, int z)>();
    while (true)
    {
        var packet = cancelledPeer.GetStream().HandlePacket() ?? throw new Exception("replacement area response missing");
        if (packet.Code == ChunkBatchProtocol.AreaCode)
        {
            Check(ChunkBatchProtocol.TryReadAreaResult(packet.Data, out int id, out bool success) && id == 46 && success,
                "cancelled area reported completion");
            break;
        }
        Check(packet.Code != ChunkBatchProtocol.EmptyChunksCode, "replacement sent empty coordinates");
        if (packet.Code == ChunkBatchProtocol.ResponseCode)
        {
            Check(ChunkBatchProtocol.TryReadResponse(packet.Data, out var snapshots), "invalid replacement snapshot");
            foreach (var snapshot in snapshots)
            {
                var data = new ChunkData();
                data.Deserialize(snapshot);
                if (Math.Abs(data.X) <= 2 && Math.Abs(data.Y) <= 2 && Math.Abs(data.Z) <= 2)
                    replacementCoordinates.Add((data.X, data.Y, data.Z));
            }
        }
    }
    for (int x = -2; x <= 2; x++)
    for (int y = -2; y <= 2; y++)
    for (int z = -2; z <= 2; z++)
        Check(interactions.HasSentChunk(cancelledPlayer, x, y, z), "replacement area omitted a subscription");
    Check(!interactions.HasSentChunk(cancelledPlayer, 3, 0, 0), "cancelled area kept an out-of-range subscription");

    using (var context = factory.CreateDbContext())
        context.Database.ExecuteSqlRaw("""
            WITH RECURSIVE n(i) AS (VALUES(-9) UNION ALL SELECT i + 1 FROM n WHERE i < 9)
            INSERT INTO Chunks (X, Y, Z)
            SELECT a.i, b.i, c.i FROM n a, n b, n c
            WHERE NOT EXISTS (SELECT 1 FROM Chunks WHERE X = a.i AND Y = b.i AND Z = c.i)
            """);
    using var largePeer = new TcpClient();
    largePeer.Connect((IPEndPoint)listener.LocalEndpoint);
    using var largeSocket = listener.AcceptTcpClient();
    var largePlayer = new NetworkPlayer(largeSocket)
        { Player = player, HasTransform = true, Transform = new PlayerTransformData() };
    largePeer.GetStream().ReadTimeout = 120000;
    requests.QueueArea(largePlayer, 44, 0, 0, 0, 9);
    var largeCoordinates = new HashSet<(int x, int y, int z)>();
    while (true)
    {
        var packet = largePeer.GetStream().HandlePacket() ?? throw new Exception("large area response missing");
        if (packet.Code == ChunkBatchProtocol.AreaCode)
        {
            Check(ChunkBatchProtocol.TryReadAreaResult(packet.Data, out int id, out bool success) && id == 44 && success,
                "large area failed");
            break;
        }
        Check(packet.Code != ChunkBatchProtocol.EmptyChunksCode, "large area sent empty coordinates");
        if (packet.Code == ChunkBatchProtocol.ResponseCode)
        {
            Check(ChunkBatchProtocol.TryReadResponse(packet.Data, out var snapshots), "invalid large area snapshot");
            foreach (var snapshot in snapshots)
            {
                var data = new ChunkData();
                data.Deserialize(snapshot);
                Check(data.Blocks.Length > 0 && largeCoordinates.Add((data.X, data.Y, data.Z)),
                    "invalid or duplicate large area chunk");
            }
        }
    }
    for (int x = -9; x <= 9; x++)
    for (int y = -9; y <= 9; y++)
    for (int z = -9; z <= 9; z++)
        Check(interactions.HasSentChunk(largePlayer, x, y, z), "large area omitted a subscription");

    using (var context = factory.CreateDbContext())
    {
        var chunk = context.Chunks.Single(value => value.X == 5 && value.Y == 0 && value.Z == 0);
        context.Blocks.RemoveRange(chunk.Blocks);
        for (int y = 0; y < 16; y++)
        for (int z = 0; z < 16; z++)
        for (int x = 0; x < 16; x++)
            chunk.Blocks.Add(new Block { X = (byte)x, Y = (byte)y, Z = (byte)z,
                Type = "Probe.LOD", Surface = true, Health = 20 });
        context.SaveChanges();
    }
    typeof(NetworkPlayer).GetProperty(nameof(NetworkPlayer.RenderDistance))!.SetValue(largePlayer, 9);
    requests.QueueArea(largePlayer, 52, 0, 0, 0, 9, resetSubscriptions: true);
    ChunkData? lodSnapshot = null;
    while (true)
    {
        var packet = largePeer.GetStream().HandlePacket() ?? throw new Exception("LOD refresh response missing");
        if (packet.Code == ChunkBatchProtocol.AreaCode)
        {
            Check(ChunkBatchProtocol.TryReadAreaResult(packet.Data, out int id, out bool success) && id == 52 && success,
                "LOD refresh failed");
            break;
        }
        if (packet.Code != ChunkBatchProtocol.ResponseCode) continue;
        Check(ChunkBatchProtocol.TryReadResponse(packet.Data, out var snapshots), "invalid LOD batch");
        foreach (var snapshot in snapshots)
        {
            var data = new ChunkData();
            data.Deserialize(snapshot);
            if (data.X == 5 && data.Y == 0 && data.Z == 0) lodSnapshot = data;
        }
    }
    Check(lodSnapshot is { LodCellSize: 2, Blocks.Length: 512 } &&
        interactions.HasSentChunk(largePlayer, 5, 0, 0, 2),
        "server did not replace the full snapshot with the selected coarse LOD");
    requests.QueueArea(largePlayer, 51, 0, 0, 0, 3, resetSubscriptions: true, forward: (1f, 0f, 0f));
    while ((largePeer.GetStream().HandlePacket() ?? throw new Exception("view area response missing")).Code !=
           ChunkBatchProtocol.AreaCode) { }
    Check(interactions.HasSentChunk(largePlayer, 3, 0, 0) && interactions.HasSentChunk(largePlayer, -2, 0, 0) &&
        !interactions.HasSentChunk(largePlayer, -3, 0, 0) && !interactions.HasSentChunk(largePlayer, 0, 3, 3),
        "area request was not limited to the view and nearby chunks");

    for (int i = 0; i < count; i++)
        Check(requests.TryQueue(networkPlayer, new ChunkRequestData { X = 10 }), "generated chunk request rejected");
    for (int i = 0; i < count; i++)
        Check(ReadSnapshot().Blocks.Length == 3, "generated snapshot omitted the surface depth");
    using (var context = factory.CreateDbContext())
    {
        var saved = context.Chunks.Include(chunk => chunk.Blocks).Where(chunk => chunk.X == 10 && chunk.Y == 0 && chunk.Z == 0).ToArray();
        Check(saved.Length == 1 && saved[0].Blocks.Count == 3, "concurrent generation did not save exactly one complete chunk");
        var first = saved[0].Blocks.Single(block => block.X == 1);
        var second = saved[0].Blocks.Single(block => block.X == 2);
        var hidden = saved[0].Blocks.Single(block => block.X == 3);
        Check(first.Type == "Probe.Generated" && first.Surface && !first.Opaque && first.Health == 7 &&
            second.Surface && second.Opaque && second.Health == 20 &&
            !hidden.Surface && hidden.Opaque && hidden.Health == 20,
            "generated block properties were not persisted correctly");
    }

    Parallel.For(0, 20, i => generator.GenerateChunkBlocks(i + 10, 0, 0));
    Check(!generator.ConcurrentCalls, "loaded mod world generator was entered concurrently");
    TerrainRegression.Run();
    DepthProbe.Run();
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
    public (int x, int y, int z)? PauseChunk;
    public readonly ManualResetEventSlim FarChunkReached = new();
    public readonly ManualResetEventSlim ResumeFarChunk = new();

    public override List<Block> GetChunkBlocks(int x, int y, int z)
    {
        if (Interlocked.Increment(ref active) != 1) ConcurrentCalls = true;
        Interlocked.Increment(ref Calls);
        Thread.Sleep(5);
        if (PauseChunk == (x, y, z))
        {
            FarChunkReached.Set();
            if (!ResumeFarChunk.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException("far chunk pause timed out");
        }
        Interlocked.Decrement(ref active);
        if (x == 10 && y == 0 && z == 0)
            return [
                new Block { X = 1, Y = 2, Z = 3, Type = "Probe.Generated", Surface = true, Opaque = false, Health = 7 },
                new Block { X = 2, Y = 2, Z = 3, Type = "Probe.Generated", Surface = true, Health = 0 },
                new Block { X = 3, Y = 2, Z = 3, Type = "Probe.Hidden", Surface = false }
            ];
        return [];
    }
}
