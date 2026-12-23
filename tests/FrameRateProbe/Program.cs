using System.Diagnostics;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;
using ModForge.Client.World;
using ModForge.Core;
using ModForge.Core.Network;

WorldSettings.MinRenderDistance = 2;
if (args[0] == "queue")
{
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    using var connection = ClientConnection.Connect("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "QueueProbe");
    using var peer = listener.AcceptTcpClient();
    const int count = 220;
    var send = Task.Run(() =>
    {
        for (int i = 0; i < count; i++)
        {
            var data = new byte[4096];
            BinaryPrimitives.WriteInt32LittleEndian(data, i);
            peer.GetStream().SendPacket(new NetworkPacket(77, data));
        }
    });
    var queue = (ConcurrentQueue<NetworkPacket>)typeof(ClientConnection)
        .GetField("packets", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(connection)!;
    if (!SpinWait.SpinUntil(() => queue.Count == 128, 5000))
        throw new Exception($"Receive queue did not reach its limit: {queue.Count}");
    Thread.Sleep(200);
    if (queue.Count != 128) throw new Exception("Receive queue exceeded its limit");
    for (int i = 0; i < count; i++)
    {
        NetworkPacket? packet = null;
        if (!SpinWait.SpinUntil(() => connection.TryReceive(out packet), 5000) ||
            BinaryPrimitives.ReadInt32LittleEndian(packet!.Data) != i)
            throw new Exception($"Queued packet {i} was lost or reordered");
    }
    send.GetAwaiter().GetResult();
    for (int i = 0; i < 160; i++) peer.GetStream().SendPacket(new NetworkPacket(77, new byte[1024]));
    if (!SpinWait.SpinUntil(() => queue.Count == 128, 5000))
        throw new Exception("Receive queue did not fill before disconnect");
    connection.Disconnect();
    if (!queue.IsEmpty || connection.IsConnected)
        throw new Exception("Disconnect did not clear the full receive queue");
    Console.WriteLine("Bounded receive queue preserves packets and applies backpressure");
    return;
}

if (args[0] == "gpu")
{
    var selection = typeof(GameSettings).Assembly.GetType("ModForge.Client.GraphicsSelection")!;
    selection.GetMethod("ApplyStartupSelection", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [args[1]]);
}
using var game = new ModForge.Client.ModForge();
GameSettings.Current.VSync = false;
game.ApplyVSync(false);
if (args[0] == "gpu")
{
    game.Components.Add(new GpuCheck(game));
    game.Run();
}
else if (args[0] == "shadow-benchmark")
{
    ModLoader.Mods.Add(typeof(DaylightBlock).Assembly);
    var scene = new GameScene(game);
    game.Scene = scene;
    game.Components.Add(new ShadowBenchmark(game, scene));
    game.Run();
}
else if (args[0] == "daylight")
{
    ModLoader.Mods.Add(typeof(DaylightBlock).Assembly);
    var scene = new GameScene(game);
    game.Scene = scene;
    game.Components.Add(new DaylightCheck(game, scene));
    game.Run();
}
else if (args[0] == "packet")
{
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    Client.Connect("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "PacketProbe");
    using var peer = listener.AcceptTcpClient();
    var scene = new GameScene(game);
    game.Scene = scene;
    game.Components.Add(new PacketCheck(game, scene, peer));
    game.Run();
    Client.Disconnect();
}
else if (args[0] == "streaming-stability")
{
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    Client.Connect("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "StreamingProbe");
    using var peer = listener.AcceptTcpClient();
    peer.GetStream().ReadTimeout = 5000;
    peer.GetStream().HandlePacket();
    var scene = new GameScene(game);
    game.Scene = scene;
    game.Components.Add(new StreamingCheck(game, scene, peer));
    game.Run();
    Client.Disconnect();
}
else if (args[0] == "active-chunks")
{
    ModLoader.Mods.Add(typeof(DaylightBlock).Assembly);
    var scene = new GameScene(game);
    game.Scene = scene;
    game.Components.Add(new ActiveChunkCheck(game, scene));
    game.Run();
}
else
{
    GameSettings.Current.MaxClientUps = int.Parse(args[0]);
    GameSettings.Current.MaxFps = int.Parse(args[1]);
    game.Components.Add(new RateCheck(game, GameSettings.Current.MaxClientUps, GameSettings.Current.MaxFps));
    game.Run();
}

sealed class GpuCheck(ModForge.Client.ModForge game) : GameComponent(game)
{
    public override void Update(GameTime time)
    {
        var type = typeof(GameSettings).Assembly.GetType("ModForge.Client.GraphicsSelection")!;
        var renderer = (string)type.GetMethod("ActiveRenderer", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;
        if (renderer == "Unavailable") throw new Exception("OpenGL renderer unavailable");
        Console.WriteLine($"Active GPU: {renderer}");
        var memory = ((int usedKiB, int totalKiB)?)type.GetMethod("VideoMemory", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
        if (memory is { } value && (value.usedKiB < 0 || value.totalKiB <= 0 || value.usedKiB > value.totalKiB))
            throw new Exception("Invalid video memory information");
        Console.WriteLine(memory is { } vram ? $"GPU-wide VRAM: {vram.usedKiB}/{vram.totalKiB} KiB" : "GPU-wide VRAM: N/A");
        game.Exit();
    }
}

sealed class StreamingCheck(ModForge.Client.ModForge game, GameScene scene, TcpClient peer) : GameComponent(game)
{
    public override void Update(GameTime time)
    {
        GameSettings.Current.RenderDistance = WorldSettings.MinRenderDistance;
        GameSettings.Current.UpdateDistance = WorldSettings.MinRenderDistance;
        var type = typeof(GameScene);
        var update = type.GetMethod("UpdateChunks", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var requested = (HashSet<(int x, int y, int z)>)type
            .GetField("requestedChunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        var loaded = (HashSet<(int x, int y, int z)>)type
            .GetField("loadedChunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        var idField = type.GetField("areaRequestId", BindingFlags.Instance | BindingFlags.NonPublic)!;
        scene.Player.Position = new Vector3(0.1f, 1, 1);
        update.Invoke(scene, [1d]);
        int id = (int)idField.GetValue(scene)!;
        NetworkPacket packet;
        do packet = peer.GetStream().HandlePacket() ?? throw new Exception("Missing area request");
        while (packet.Code != ChunkBatchProtocol.AreaCode);
        if (!ChunkBatchProtocol.TryReadAreaRequest(packet.Data, out int sentId, out _, out _, out _, out _) || sentId != id)
            throw new Exception("Invalid initial area request");
        peer.GetStream().SendPacket(new NetworkPacket(ChunkBatchProtocol.AreaCode,
            ChunkBatchProtocol.WriteAreaResult(id, false)));
        if (!SpinWait.SpinUntil(() =>
        {
            scene.Update(new GameTime());
            return !(bool)type.GetField("areaRequestPending", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        }, 5000) || loaded.Count != 0)
            throw new Exception("Failed area was treated as empty and ready");
        update.Invoke(scene, [1d]);
        int retryId = (int)idField.GetValue(scene)!;
        do packet = peer.GetStream().HandlePacket() ?? throw new Exception("Missing area retry");
        while (packet.Code != ChunkBatchProtocol.AreaCode);
        if (retryId == id) throw new Exception("Failed area was not retried");
        peer.GetStream().SendPacket(new NetworkPacket(BlockInteractionProtocol.UpdateCode,
            BlockInteractionProtocol.WriteUpdate(new BlockInteractionUpdate(16, 1, 1, typeof(ModForge.Client.Blocks.BasicBlock).FullName!, 20))));
        if (!SpinWait.SpinUntil(() =>
        {
            scene.Update(new GameTime());
            return loaded.Contains((1, 0, 0));
        }, 5000)) throw new Exception("Update to an empty chunk was lost before area completion");
        peer.GetStream().SendPacket(new NetworkPacket(ChunkBatchProtocol.ResponseCode, [0]));
        peer.GetStream().SendPacket(new NetworkPacket(ChunkBatchProtocol.AreaCode,
            ChunkBatchProtocol.WriteAreaResult(retryId, true)));
        if (!SpinWait.SpinUntil(() =>
        {
            scene.Update(new GameTime());
            return !(bool)type.GetField("areaRequestPending", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        }, 5000) || loaded.Count != 1)
            throw new Exception("Malformed snapshot was treated as an empty chunk");
        update.Invoke(scene, [1d]);
        if (loaded.Count != 0) throw new Exception("Resynchronization retained stale chunks");
        retryId = (int)idField.GetValue(scene)!;
        do packet = peer.GetStream().HandlePacket() ?? throw new Exception("Missing corrupt snapshot retry");
        while (packet.Code != ChunkBatchProtocol.AreaCode);
        if (!ChunkBatchProtocol.TryReadAreaRequest(packet.Data, out int retriedId, out _, out _, out _,
            out _, out _, out bool resetSubscriptions) || retriedId != retryId || !resetSubscriptions)
            throw new Exception("Malformed snapshot did not request fresh subscriptions");
        peer.GetStream().SendPacket(new NetworkPacket(BlockInteractionProtocol.UpdateCode,
            BlockInteractionProtocol.WriteUpdate(new BlockInteractionUpdate(16, 1, 1, typeof(ModForge.Client.Blocks.BasicBlock).FullName!, 20))));
        if (!SpinWait.SpinUntil(() =>
        {
            scene.Update(new GameTime());
            return loaded.Contains((1, 0, 0));
        }, 5000)) throw new Exception("Update to an empty chunk was lost before area completion");
        peer.GetStream().SendPacket(new NetworkPacket(ChunkBatchProtocol.AreaCode,
            ChunkBatchProtocol.WriteAreaResult(retryId, true)));
        if (!SpinWait.SpinUntil(() =>
        {
            scene.Update(new GameTime());
            return loaded.Count == requested.Count &&
                !(bool)type.GetField("areaRequestPending", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        }, 5000)) throw new Exception("Area did not finish loading");
        for (int i = 0; i < 240; i++)
        {
            scene.Player.Position = new Vector3(i % 2 == 0 ? -0.01f : 0.01f, 1, 1);
            update.Invoke(scene, [1d]);
        }
        if ((int)idField.GetValue(scene)! != retryId || loaded.Count != requested.Count)
            throw new Exception("Stationary boundary jitter triggered another area request");
        Console.WriteLine("Stationary chunk boundary did not trigger a repeat request over 240 simulated seconds");
        game.Exit();
    }
}

sealed class ActiveChunkCheck(ModForge.Client.ModForge game, GameScene scene) : GameComponent(game)
{
    public override void Update(GameTime time)
    {
        GameSettings.Current.RenderDistance = 2;
        GameSettings.Current.UpdateDistance = 2;
        var type = typeof(GameScene);
        var update = type.GetMethod("UpdateChunks", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var chunks = (Dictionary<(int, int, int), Chunk>)type.GetField("chunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        var loaded = (HashSet<(int, int, int)>)type.GetField("loadedChunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        var updatingCount = type.GetProperty("DebugUpdatingChunks", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var drawingCount = type.GetProperty("DebugDrawingChunks", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var shadows = type.GetProperty("ShadowChunks", BindingFlags.Instance | BindingFlags.NonPublic)!;
        scene.Player.Position = new Vector3(16.5f, 1, 1);
        update.Invoke(scene, [0d]);
        var chunk = new Chunk(scene, new ChunkData { X = 3, Size = 16,
            TypeSet = [typeof(DaylightBlock).FullName!, typeof(ActiveProbeBlock).FullName!],
            Blocks = [new BlockData { X = 1, Y = 1, Z = 1 }, new BlockData { X = 2, Y = 1, Z = 1, T = 1 },
                new BlockData { X = 4, Y = 1, Z = 1, T = 1 }] });
        bool IsShadowCaster() => ((IEnumerable<Chunk>)shadows.GetValue(scene)!).Contains(chunk);
        chunks.Add((3, 0, 0), chunk);
        loaded.Add((3, 0, 0));
        loaded.Add((3, 1, 0));
        scene.Add(chunk);
        chunk.Update(time);
        if (!IsShadowCaster()) throw new Exception("Active chunk was not indexed for shadows");
        var child = chunk.OfType<ActiveProbeBlock>().First();
        var nested = new ActiveProbeBlock(child);
        child.Add(nested);
        typeof(Chunk).GetMethod("InvalidateLighting", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(chunk, null);
        scene.Player.Position = new Vector3(0.5f, 1, 1);
        update.Invoke(scene, [0d]);
        if (chunks.ContainsKey((3, 0, 0)) || loaded.Contains((3, 0, 0)) || loaded.Contains((3, 1, 0)) ||
            game.Components.Contains(chunk) || game.Components.Contains(child) || game.Components.Contains(nested) ||
            IsShadowCaster() || (int)updatingCount.GetValue(scene)! != 0)
            throw new Exception("Out-of-range chunks or their components were not unloaded");
        foreach (var name in new[] { "dirtyMeshes", "priorityMeshes", "changedMeshes" })
            if (((Queue<Chunk>)type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!).Contains(chunk))
                throw new Exception("Unloaded chunk remains referenced by mesh queue");
        scene.Player.Position = new Vector3(16.5f, 1, 1);
        update.Invoke(scene, [0d]);
        var requested = (HashSet<(int, int, int)>)type.GetField("requestedChunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        if (!requested.Contains((3, 0, 0)) || loaded.Contains((3, 0, 0)))
            throw new Exception("Returning to an unloaded chunk did not request a fresh snapshot");
        var accept = type.GetMethod("AcceptChunk", BindingFlags.Instance | BindingFlags.NonPublic)!;
        GameSettings.Current.RenderDistance = 3;
        GameSettings.Current.UpdateDistance = 2;
        scene.Player.Position = new Vector3(0.5f, 1, 1);
        update.Invoke(scene, [0d]);
        if (requested.Count != 343) throw new Exception("Loading radius should be the larger distance");
        accept.Invoke(scene, [new ChunkData { X = 3, Size = 16,
            TypeSet = [typeof(ActiveProbeBlock).FullName!], Blocks = [new BlockData { X = 1, Y = 1, Z = 1 }] }, time]);
        var distant = chunks[(3, 0, 0)];
        distant.Update(time);
        accept.Invoke(scene, [new ChunkData { X = 3, Y = 3, Z = 3, Size = 16, LodCellSize = 16,
            TypeSet = [typeof(DaylightBlock).FullName!], Blocks = [new BlockData()] }, time]);
        var coarseKey = (3, 3, 3);
        var coarse = chunks[coarseKey];
        coarse.Update(time);
        if ((byte)typeof(Chunk).GetProperty("LodCellSize", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(coarse)! != 16 ||
            coarse.Octree.Raycast(new Ray(new Vector3(56, 70, 56), Vector3.Down), 30, out _, out _) ||
            (int)updatingCount.GetValue(scene)! != 0)
            throw new Exception("Coarse chunk was not visual-only");
        var meshField = typeof(Chunk).GetField("mesh", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var oldMesh = meshField.GetValue(coarse)!;
        var oldBatches = (System.Collections.IDictionary)typeof(ChunkMesh)
            .GetField("batches", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(oldMesh)!;
        var oldBuffers = oldBatches.Values.Cast<System.Collections.IEnumerable>().SelectMany(values => values.Cast<object>())
            .Select(batch => (VertexBuffer)batch.GetType().GetField("Item2")!.GetValue(batch)!).ToArray();
        if (oldBuffers.Length == 0) throw new Exception("Coarse mesh did not allocate GPU geometry");
        accept.Invoke(scene, [new ChunkData { X = 3, Y = 3, Z = 3, Size = 16, LodCellSize = 2,
            TypeSet = [typeof(DaylightBlock).FullName!], Blocks = [new BlockData()] }, time]);
        var refined = chunks[coarseKey];
        refined.Update(time);
        if (ReferenceEquals(coarse, refined) ||
            (byte)typeof(Chunk).GetProperty("LodCellSize", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(refined)! != 2 ||
            oldBuffers.Any(buffer => !buffer.IsDisposed))
            throw new Exception("Finer chunk snapshot did not replace/dispose the coarse mesh");
        type.GetMethod("ApplyBlockUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(scene, [new BlockInteractionUpdate(56, 56, 56, "", 0)]);
        if (refined.OfType<Block>().Count() != 1)
            throw new Exception("Block update corrupted a coarse chunk");
        scene.Remove(refined);
        chunks.Remove(coarseKey);
        loaded.Remove(coarseKey);
        var distantChild = distant.OfType<ActiveProbeBlock>().First();
        var distantNested = new ActiveProbeBlock(distantChild);
        distantChild.Add(distantNested);
        if (distantChild.Enabled || distantNested.Enabled || !distantChild.Visible ||
            (int)updatingCount.GetValue(scene)! != 0)
            throw new Exception("Rendered chunk outside update distance was not paused");
        type.GetMethod("ApplyBlockUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(scene, [new BlockInteractionUpdate(50, 1, 1, typeof(ActiveProbeBlock).FullName!, 20)]);
        if (distant.OfType<ActiveProbeBlock>().Count() != 2 || distant.OfType<ActiveProbeBlock>().Any(block => block.Enabled))
            throw new Exception("Server change outside update distance was lost or activated");
        scene.Draw(time);
        if ((int)drawingCount.GetValue(scene)! != 1)
            throw new Exception("Visible non-batched chunk was not counted as drawing");
        GameSettings.Current.RenderDistance = 2;
        GameSettings.Current.UpdateDistance = 3;
        scene.Camera.Position = new Vector3(0.5f, 1, 1);
        scene.Camera.Rotation = new Quaternion(0, MathHelper.PiOver2, 0, 1);
        update.Invoke(scene, [0d]);
        scene.Draw(time);
        if (distantChild.Enabled || (int)updatingCount.GetValue(scene)! != 0)
            throw new Exception("Distant chunk behind the camera was updated");
        scene.Camera.Rotation = new Quaternion(0, -MathHelper.PiOver2, 0, 1);
        update.Invoke(scene, [0d]);
        scene.Draw(time);
        if (!distantChild.Enabled || !distantNested.Enabled || distantChild.Visible || distantNested.Visible ||
            (int)updatingCount.GetValue(scene)! != 1 || (int)drawingCount.GetValue(scene)! != 0 ||
            !chunks.ContainsKey((3, 0, 0)) || requested.Count != 343)
            throw new Exception("Update-only chunk was not retained, updated and hidden");
        distantNested.Enabled = false;
        GameSettings.Current.UpdateDistance = 2;
        GameSettings.Current.RenderDistance = 3;
        update.Invoke(scene, [0d]);
        GameSettings.Current.UpdateDistance = 3;
        update.Invoke(scene, [0d]);
        if (!distantChild.Enabled || distantNested.Enabled || !distantNested.Visible)
            throw new Exception("Original component state was not preserved across range changes");
        type.GetMethod("ApplyBlockUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(scene, [new BlockInteractionUpdate(49, 1, 1, "", 0)]);
        if (game.Components.Contains(distantChild) || game.Components.Contains(distantNested))
            throw new Exception("Server block removal left descendant components registered");
        scene.Draw(time);
        if ((int)updatingCount.GetValue(scene)! != 1 || (int)drawingCount.GetValue(scene)! != 1)
            throw new Exception("Non-empty chunk was not counted");
        var apply = type.GetMethod("ApplyBlockUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!;
        apply.Invoke(scene, [new BlockInteractionUpdate(50, 1, 1, "", 0)]);
        if ((int)updatingCount.GetValue(scene)! != 0 || (int)drawingCount.GetValue(scene)! != 0)
            throw new Exception("Chunk remained counted after its last block was removed");
        if (chunks.ContainsKey((3, 0, 0)) || !loaded.Contains((3, 0, 0)))
            throw new Exception("Empty chunk object was retained or its server subscription was lost");
        scene.Draw(time);
        if ((int)updatingCount.GetValue(scene)! != 0 || (int)drawingCount.GetValue(scene)! != 0)
            throw new Exception("Empty chunk was counted after drawing");
        apply.Invoke(scene, [new BlockInteractionUpdate(50, 1, 1, typeof(ActiveProbeBlock).FullName!, 20)]);
        scene.Draw(time);
        if ((int)updatingCount.GetValue(scene)! != 1 || (int)drawingCount.GetValue(scene)! != 1)
            throw new Exception("Chunk was not counted after a block was added again");
        accept.Invoke(scene, [new ChunkData { Y = 1, Z = 1, Size = 16,
            TypeSet = [typeof(ActiveProbeBlock).FullName!],
            Blocks = [new BlockData { X = 1, Y = 1, Z = 1, Surface = false },
                new BlockData { X = 2, Y = 1, Z = 1, Surface = false }] }, time]);
        var depthOnly = chunks[(0, 1, 1)];
        depthOnly.Update(time);
        var depthChild = depthOnly.OfType<ActiveProbeBlock>().First();
        if (depthChild.Enabled || (int)updatingCount.GetValue(scene)! != 1)
            throw new Exception("Depth-only chunk was updating or counted");
        scene.BlockPredictions.Predict(901, (1, 17, 17), true, null, 20);
        scene.BlockPredictions.Process(new NetworkPacket(BlockInteractionProtocol.PredictionResultCode,
            BlockInteractionProtocol.WritePredictionResult(901, [])));
        depthChild = depthOnly.OfType<ActiveProbeBlock>().Single(block => block.Position.X == 1);
        if (depthChild.Enabled || (int)updatingCount.GetValue(scene)! != 1)
            throw new Exception("Rejected depth block prediction activated its chunk");
        apply.Invoke(scene, [new BlockInteractionUpdate(1, 17, 17, typeof(ActiveProbeBlock).FullName!, 20)]);
        if (!depthChild.Enabled || (int)updatingCount.GetValue(scene)! != 2)
            throw new Exception("Exposed depth block did not activate its chunk");
        apply.Invoke(scene, [new BlockInteractionUpdate(1, 17, 17, typeof(ActiveProbeBlock).FullName!, 20, false)]);
        if (depthChild.Enabled || (int)updatingCount.GetValue(scene)! != 1)
            throw new Exception("Chunk without surface blocks remained active");
        apply.Invoke(scene, [new BlockInteractionUpdate(1, 17, 17, "", 0)]);
        apply.Invoke(scene, [new BlockInteractionUpdate(2, 17, 17, "", 0)]);
        for (int i = 0; i < 50; i++)
        {
            apply.Invoke(scene, [new BlockInteractionUpdate(1, 17, 17, typeof(DaylightBlock).FullName!, 20)]);
            var transient = chunks[(0, 1, 1)];
            apply.Invoke(scene, [new BlockInteractionUpdate(1, 17, 17, "", 0)]);
            if (chunks.ContainsKey((0, 1, 1)) || game.Components.Contains(transient))
                throw new Exception("Empty chunk accumulated after repeated block changes");
            foreach (var name in new[] { "dirtyMeshes", "priorityMeshes", "changedMeshes" })
                if (((Queue<Chunk>)type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!).Contains(transient))
                    throw new Exception("Empty chunk is still retained by a mesh queue");
        }
        loaded.Remove((0, 1, 1));
        GameSettings.Current.RenderDistance = 2;
        GameSettings.Current.UpdateDistance = 2;
        update.Invoke(scene, [0d]);
        if (requested.Count != 125 || chunks.ContainsKey((3, 0, 0)))
            throw new Exception("Chunk was not unloaded after leaving both ranges");
        var fluid = type.GetField("fluidPrediction", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        var fluidType = fluid.GetType();
        var fluidQueue = (Queue<(int x, int y, int z)>)fluidType.GetField("queue", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(fluid)!;
        var fluidQueued = (HashSet<(int x, int y, int z)>)fluidType.GetField("queued", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(fluid)!;
        var staleFluid = (16000, 1, 1);
        var nearbyFluid = (16, 1, 1);
        fluidQueue.Enqueue(staleFluid);
        fluidQueued.Add(staleFluid);
        fluidQueue.Enqueue(nearbyFluid);
        fluidQueued.Add(nearbyFluid);
        for (int x = 1; x <= 10; x++)
        {
            scene.Player.Position = new Vector3(x * 16 + 0.5f, 1, 1);
            update.Invoke(scene, [0d]);
            if (x == 1 && (fluidQueue.Contains(staleFluid) || fluidQueued.Contains(staleFluid) ||
                !fluidQueue.Contains(nearbyFluid) || !fluidQueued.Contains(nearbyFluid)))
                throw new Exception("Unloaded fluid queue entries were not pruned correctly");
            int edge = x + 2;
            accept.Invoke(scene, [new ChunkData { X = edge, Size = 16,
                TypeSet = [typeof(DaylightBlock).FullName!], Blocks = [new BlockData { X = 1, Y = 1, Z = 1 }] }, time]);
            if (chunks.Count != Math.Min(x, 5) || loaded.Count != chunks.Count ||
                !chunks.ContainsKey((edge, 0, 0)) || chunks.Keys.Any(key => Math.Abs(key.Item1 - x) > 2))
                throw new Exception($"Loaded chunks accumulated after moving to chunk {x}");
        }
        for (int center = 20; center <= 23; center++)
        {
            scene.Player.Position = new Vector3(center * 16 + 0.5f, 1, 1);
            update.Invoke(scene, [0d]);
            for (int x = center - 2; x <= center + 2; x++)
            for (int y = -2; y <= 2; y++)
            for (int z = -2; z <= 2; z++)
            {
                if (chunks.ContainsKey((x, y, z))) continue;
                accept.Invoke(scene, [new ChunkData { X = x, Y = y, Z = z, Size = 16,
                    TypeSet = [typeof(ActiveProbeBlock).FullName!], Blocks = [new BlockData { X = 1, Y = 1, Z = 1 }] }, time]);
                chunks[(x, y, z)].Update(time);
            }
            if (chunks.Count != 125 || loaded.Count != 125 || (int)updatingCount.GetValue(scene)! != 125 ||
                chunks.Keys.Any(key => Math.Abs(key.Item1 - center) > 2 || Math.Abs(key.Item2) > 2 || Math.Abs(key.Item3) > 2))
                throw new Exception($"Three-dimensional chunk range grew after moving to {center}");
        }
        var refresh = (Queue<((int x, int y, int z) chunk, (int, int, int) section)>)
            type.GetField("daylightRefresh", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        var refreshPending = (HashSet<((int x, int y, int z) chunk, (int, int, int) section)>)
            type.GetField("daylightPending", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        var staleRefresh = ((1000, 0, 0), (99, 99, 99));
        var liveRefresh = ((22, 0, 0), (99, 99, 99));
        refresh.Enqueue(staleRefresh);
        refreshPending.Add(staleRefresh);
        refresh.Enqueue(liveRefresh);
        refreshPending.Add(liveRefresh);
        scene.Player.Position = new Vector3(24 * 16 + 0.5f, 1, 1);
        update.Invoke(scene, [0d]);
        if (refresh.Contains(staleRefresh) || refreshPending.Contains(staleRefresh) ||
            !refresh.Contains(liveRefresh) || !refreshPending.Contains(liveRefresh))
            throw new Exception("Unloaded daylight work was not pruned correctly");
        Console.WriteLine("Out-of-range chunks, child components, and mesh queues unload correctly");
        game.Exit();
    }
}

public sealed class ActiveProbeBlock(GameObject parent) : Block(parent)
{
    public static int Updates, Draws;
    public override void Update(GameTime gameTime) => Updates++;
    public override void Draw(GameTime gameTime) => Draws++;
}

sealed class ShadowBenchmark(ModForge.Client.ModForge game, GameScene scene) : GameComponent(game)
{
    public override void Update(GameTime time)
    {
        var chunks = (Dictionary<(int, int, int), Chunk>)typeof(GameScene)
            .GetField("chunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        var data = (from x in Enumerable.Range(0, 16)
                    from z in Enumerable.Range(0, 16)
                    select new BlockData { X = (byte)x, Y = 1, Z = (byte)z }).ToArray();
        for (int x = -3; x <= 3; x++)
        for (int z = -3; z <= 3; z++)
        {
            var chunk = new Chunk(scene, new ChunkData { X = x, Z = z, Size = 16,
                TypeSet = [typeof(DaylightBlock).FullName!], Blocks = data });
            chunks.Add((x, 0, z), chunk);
            scene.Add(chunk);
            chunk.Update(time);
        }
        scene.Camera.Position = new Vector3(0, 4, 0);
        GameSettings.Current.ShadowQuality = ShadowQualityLevel.High;
        var meshField = typeof(Chunk).GetField("mesh", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var dirtyField = typeof(ChunkMesh).GetField("dirtySections", BindingFlags.Instance | BindingFlags.NonPublic)!;
        int DirtyCount() => chunks.Values.Sum(chunk =>
            ((HashSet<(int, int, int)>)dirtyField.GetValue(meshField.GetValue(chunk)!)!).Count);
        void SetTime(double value) => scene.WorldTime.Process(new NetworkPacket(WorldTimeData.PacketCode,
            new WorldTimeData { NormalizedTime = value, DayLengthSeconds = 1200 }.Serialize()));
        double Draw(double value)
        {
            SetTime(value);
            int before = DirtyCount();
            var watch = Stopwatch.StartNew();
            scene.Draw(time);
            int rebuilt = before - DirtyCount();
            if (rebuilt is < 0 or > 2)
                throw new Exception($"Shadow frame rebuilt {rebuilt} sections instead of at most two");
            return watch.Elapsed.TotalMilliseconds;
        }
        if (DirtyCount() < 20) throw new Exception("Shadow benchmark did not create enough dirty sections");
        double night = Draw(0);
        double dawn = Draw(0.255);
        double day = Draw(0.5);
        for (int i = 0; i < 500 && DirtyCount() > 0; i++) Draw(0.5);
        if (DirtyCount() != 0) throw new Exception("Offscreen shadow meshes never finished rebuilding");
        for (int i = 0; i < 20; i++) Draw(i % 2 == 0 ? 0.255 : 0.745);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long managedBefore = GC.GetTotalMemory(true);
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        long residentBefore = process.WorkingSet64;
        for (int i = 0; i < 200; i++) Draw(i % 2 == 0 ? 0.255 : 0.745);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long managedGrowth = GC.GetTotalMemory(true) - managedBefore;
        process.Refresh();
        long residentGrowth = process.WorkingSet64 - residentBefore;
        if (managedGrowth > 8 * 1024 * 1024)
            throw new Exception($"Managed memory grew by {managedGrowth} bytes during repeated sunrise/sunset frames");
        Console.WriteLine($"49 chunks shadow pass: night={night:F1}ms dawn={dawn:F1}ms day={day:F1}ms");
        Console.WriteLine($"200 sunrise/sunset frames: managed delta={managedGrowth / 1024} KiB, RSS delta={residentGrowth / 1024} KiB");
        game.Exit();
    }
}

[ChunkBatched]
public sealed class DaylightBlock(GameObject parent) : Block(parent), IChunkBatchedBlock
{
    private static Texture2D? texture;
    public Texture2D GetChunkTexture()
    {
        if (texture == null)
        {
            texture = new Texture2D(GraphicsDevice, 1, 1);
            texture.SetData([Color.White]);
        }
        return texture;
    }
}

[ChunkBatched]
public sealed class DaylightPlant : Block, IChunkBatchedBlock, ICrossedPlantBlock
{
    private static Texture2D? texture;
    public DaylightPlant(GameObject parent) : base(parent) => SetMaxHealth(1);
    public override bool IsTransparent => true;
    public override bool IsSolid => false;
    public override bool IsCutout => true;
    public Texture2D GetChunkTexture()
    {
        if (texture == null)
        {
            texture = new Texture2D(GraphicsDevice, 1, 1);
            texture.SetData([Color.White]);
        }
        return texture;
    }
}

sealed class DaylightCheck(ModForge.Client.ModForge game, GameScene scene) : GameComponent(game)
{
    public override void Update(GameTime time)
    {
        var chunks = (Dictionary<(int, int, int), Chunk>)typeof(GameScene)
            .GetField("chunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        var meshField = typeof(Chunk).GetField("mesh", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var dirtyField = typeof(ChunkMesh).GetField("dirtySections", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var flush = typeof(ChunkMesh).GetMethod("FlushChanges", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var meshes = new List<object>();
        for (int x = 0; x < 3; x++)
        {
            var chunk = new Chunk(scene, new ChunkData
            {
                X = x, Size = 16, TypeSet = [typeof(DaylightBlock).FullName!],
                Blocks = [new BlockData { X = 1, Y = 1, Z = 1 },
                    new BlockData { X = 9, Y = 1, Z = 1 },
                    new BlockData { X = 1, Y = 1, Z = 9 },
                    new BlockData { X = 9, Y = 1, Z = 9 }]
            });
            chunks.Add((x, 0, 0), chunk);
            scene.Add(chunk);
            chunk.Update(time);
            meshes.Add(meshField.GetValue(chunk)!);
        }
        foreach (var mesh in meshes) flush.Invoke(mesh, null);
        var firstChunk = chunks[(0, 0, 0)];
        var oldTargets = game.GraphicsDevice.GetRenderTargets();
        var oldViewport = game.GraphicsDevice.Viewport;
        var oldQuality = GameSettings.Current.ShadowQuality;
        using (var target = new RenderTarget2D(game.GraphicsDevice, 128, 128, false, SurfaceFormat.Color, DepthFormat.Depth24))
        {
            try
            {
                GameSettings.Current.ShadowQuality = ShadowQualityLevel.None;
                scene.Camera.Position = new Vector3(1, 1, 6);
                scene.Camera.Rotation = Quaternion.Identity;
                scene.Camera.AspectRatio = 1;
                Color Render(double timeOfDay)
                {
                    scene.WorldTime.Process(new NetworkPacket(WorldTimeData.PacketCode,
                        new WorldTimeData { NormalizedTime = timeOfDay, DayLengthSeconds = 1200 }.Serialize()));
                    game.GraphicsDevice.SetRenderTarget(target);
                    game.GraphicsDevice.Clear(Color.Black);
                    scene.Draw(time);
                    firstChunk.Draw(time);
                    var pixels = new Color[128 * 128];
                    target.GetData(pixels);
                    return pixels[64 * 128 + 64];
                }
                var night = Render(0);
                var day = Render(0.5);
                if (day.R <= night.R + 20)
                    throw new Exception($"Terrain did not brighten in the actual render path: {night} -> {day}");
            }
            finally
            {
                GameSettings.Current.ShadowQuality = oldQuality;
                game.GraphicsDevice.SetRenderTargets(oldTargets);
                game.GraphicsDevice.Viewport = oldViewport;
            }
        }
        var plant = new BlockInteractionUpdate(7, 2, 1, typeof(DaylightPlant).FullName!, 1);
        firstChunk.ApplyUpdate(plant);
        scene.BlockPredictions.Predict(10, (7, 2, 1), true, null, 1);
        if (firstChunk.OfType<DaylightPlant>().Any())
            throw new Exception("Plant did not disappear immediately after predicted mining");
        scene.BlockPredictions.Process(new NetworkPacket(BlockInteractionProtocol.PredictionResultCode,
            BlockInteractionProtocol.WritePredictionResult(10, [plant])));
        if (!firstChunk.OfType<DaylightPlant>().Any())
            throw new Exception("Rejected plant break was not restored");
        firstChunk.ApplyUpdate(plant with { Type = "", Health = 0 });
        var top = new BlockInteractionUpdate(5, 3, 5, typeof(DaylightBlock).FullName!, 20);
        var underneath = new BlockInteractionUpdate(5, 2, 5, typeof(DaylightBlock).FullName!, 20);
        firstChunk.ApplyUpdate(top);
        firstChunk.ApplyUpdate(underneath);
        bool HasBlock(int y) => firstChunk.OfType<DaylightBlock>().Any(block => block.Position == new Vector3(5, y, 5));
        scene.BlockPredictions.Predict(11, (5, 3, 5), true, null, 20);
        if (HasBlock(3) || !HasBlock(2))
            throw new Exception("Predicted break did not leave the inner block visible");
        scene.BlockPredictions.Process(new NetworkPacket(BlockInteractionProtocol.PredictionResultCode,
            BlockInteractionProtocol.WritePredictionResult(11, [top])));
        if (!HasBlock(3) || !HasBlock(2))
            throw new Exception("Rejected break did not restore the surface and its inner block");
        firstChunk.ApplyUpdate(top with { Type = "", Health = 0 });
        firstChunk.ApplyUpdate(underneath with { Type = "", Health = 0 });
        foreach (var mesh in meshes) flush.Invoke(mesh, null);
        var refresh = typeof(GameScene).GetMethod("RefreshDirtyMeshes", BindingFlags.Instance | BindingFlags.NonPublic)!;
        for (int i = 0; i < 20; i++) refresh.Invoke(scene, null);
        var invalidateChunk = typeof(Chunk).GetMethod("InvalidateLighting", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var invalidateNear = typeof(Chunk).GetMethod("InvalidateLightingNear", BindingFlags.Instance | BindingFlags.NonPublic)!;
        invalidateNear.Invoke(chunks[(1, 0, 0)], [new Vector3(17, 1, 1)]);
        invalidateChunk.Invoke(firstChunk, null);
        firstChunk.ApplyUpdate(new BlockInteractionUpdate(14, 2, 14, typeof(DaylightBlock).FullName!, 20));
        var firstDirty = (HashSet<(int, int, int)>)dirtyField.GetValue(meshes[0])!;
        if (!firstDirty.Contains((1, 0, 1))) throw new Exception("Changed section was not marked dirty");
        refresh.Invoke(scene, null);
        if (firstDirty.Contains((1, 0, 1)))
            throw new Exception("Direct block change waited behind old lighting work");
        foreach (var mesh in meshes) flush.Invoke(mesh, null);
        for (int i = 0; i < 20; i++) refresh.Invoke(scene, null);
        var centerMethod = typeof(GameScene).GetMethod("StreamingCenter", BindingFlags.Static | BindingFlags.NonPublic)!;
        (int, int, int) Center(float x, (int, int, int)? current) =>
            ((int, int, int))centerMethod.Invoke(null, [new Vector3(x, 1, 1), current])!;
        if (Center(-0.01f, (0, 0, 0)) != (0, 0, 0) || Center(0.01f, (-1, 0, 0)) != (-1, 0, 0) ||
            Center(-0.3f, (0, 0, 0)) != (-1, 0, 0) || Center(0.3f, (-1, 0, 0)) != (0, 0, 0) ||
            Center(-32.5f, (0, 0, 0)) != (-3, 0, 0))
            throw new Exception("Streaming center did not handle boundary jitter or movement");
        var dirty = meshes.Select(mesh => (HashSet<(int, int, int)>)dirtyField.GetValue(mesh)!).ToArray();
        scene.Update(new GameTime());
        if (dirty.Sum(set => set.Count) != 0)
            throw new Exception("Daylight unnecessarily rebuilt terrain");
        foreach (var mesh in meshes) flush.Invoke(mesh, null);
        scene.WorldTime.Process(new NetworkPacket(WorldTimeData.PacketCode,
            new WorldTimeData { NormalizedTime = 0.75, DayLengthSeconds = 1200 }.Serialize()));
        for (int i = 0; i < 10; i++)
        {
            scene.Update(new GameTime());
            if (dirty.Sum(set => set.Count) != 0)
                throw new Exception("Daylight change unnecessarily rebuilt terrain");
            foreach (var mesh in meshes) flush.Invoke(mesh, null);
        }
        var pending = (HashSet<((int, int, int), (int, int, int))>)typeof(GameScene)
            .GetField("daylightPending", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        if (pending.Count != 0) throw new Exception("Daylight changes did not finish refreshing");
        var lodChunk = new Chunk(scene, new ChunkData
        {
            X = 3, Size = 16, TypeSet = [typeof(DaylightBlock).FullName!],
            Blocks = (from x in new[] { 1, 5, 9, 13 }
                      from y in new[] { 1, 5, 9, 13 }
                      from z in new[] { 1, 5, 9, 13 }
                      select new BlockData { X = (byte)x, Y = (byte)y, Z = (byte)z }).ToArray()
        });
        chunks.Add((3, 0, 0), lodChunk);
        scene.Add(lodChunk);
        lodChunk.Update(time);
        var lodMesh = meshField.GetValue(lodChunk)!;
        var cacheField = typeof(ChunkMesh).GetField("lightCache", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var centerField = typeof(GameScene).GetField("lightCenter", BindingFlags.Instance | BindingFlags.NonPublic)!;
        typeof(GameScene).GetField("lightRadius", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(scene, 12);
        var invalidate = typeof(Chunk).GetMethod("InvalidateLighting", BindingFlags.Instance | BindingFlags.NonPublic)!;
        int CountAt(int center)
        {
            centerField.SetValue(scene, (center, 0, 0));
            invalidate.Invoke(lodChunk, null);
            flush.Invoke(lodMesh, null);
            return ((System.Collections.IDictionary)cacheField.GetValue(lodMesh)!).Count;
        }
        int fine = CountAt(3), two = CountAt(0), four = CountAt(-3), eight = CountAt(-6), chunkWide = CountAt(-9);
        if (!(fine > two && two > four && four > eight && eight > chunkWide && chunkWide == 1))
            throw new Exception($"Lighting LOD did not reduce samples: {fine}, {two}, {four}, {eight}, {chunkWide}");
        centerField.SetValue(scene, (3, 0, 0));
        GameSettings.Current.RenderDistance = 12;
        typeof(GameScene).GetMethod("UpdateChunks", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(scene, [0d]);
        if (!pending.Any(entry => entry.Item1 == (3, 0, 0)))
            throw new Exception("Player movement did not queue a lighting LOD refresh");
        pending.Clear();
        ((Queue<((int, int, int), (int, int, int))>)typeof(GameScene)
            .GetField("daylightRefresh", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!).Clear();
        GameSettings.Current.RenderDistance = 3;
        typeof(GameScene).GetMethod("UpdateChunks", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(scene, [0d]);
        if (!pending.Any(entry => entry.Item1 == (3, 0, 0)))
            throw new Exception("Render distance change did not queue a lighting LOD refresh");
        Console.WriteLine($"Lighting LOD samples: {fine}, {two}, {four}, {eight}, {chunkWide}");
        Console.WriteLine("Daylight section refresh budget passed");
        game.Exit();
    }
}

sealed class RateCheck(ModForge.Client.ModForge game, int ups, int fps) : DrawableGameComponent(game)
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private int updates, frames;

    public override void Update(GameTime time)
    {
        double seconds = clock.Elapsed.TotalSeconds;
        if (seconds >= 0.5) updates++;
        if (seconds < 3.5) return;
        double measuredUps = updates / (seconds - 0.5);
        double measuredFps = frames / (seconds - 0.5);
        Console.WriteLine($"Target UPS/FPS {ups}/{fps}: measured {measuredUps:F1}/{measuredFps:F1}");
        if (Math.Abs(measuredUps - ups) > ups * 0.12 ||
            Math.Abs(measuredFps - fps) > fps * 0.12)
            throw new Exception("Measured frame and update rates did not match their independent limits");
        game.Exit();
    }

    public override void Draw(GameTime time)
    {
        if (clock.Elapsed.TotalSeconds >= 0.5) frames++;
    }
}

sealed class PacketCheck(ModForge.Client.ModForge game, GameScene scene, TcpClient peer) : GameComponent(game)
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private bool sent, removed;

    public override void Update(GameTime time)
    {
        if (clock.Elapsed.TotalSeconds > 10) throw new Exception("Timed out receiving item drop packets");
        if (!sent)
        {
            peer.GetStream().SendPacket(new(ServerTickProtocol.Code, ServerTickProtocol.Write(40)));
            peer.GetStream().SendPacket(new(ItemDropProtocol.State, new ItemDropStateData
            {
                Id = 42, ItemId = "base:seeds", Count = 1, PositionY = 2
            }.Serialize()));
            sent = true;
        }
        else if (!removed && scene.ItemDrops.TryGet(42, out _))
        {
            if (scene.ServerTicksPerSecond != 40) throw new Exception("Server tick rate was lost");
            peer.GetStream().SendPacket(new(ItemDropProtocol.Removal, new ItemDropRemovalData { Id = 42 }.Serialize()));
            removed = true;
        }
        else if (removed && !scene.ItemDrops.TryGet(42, out _))
        {
            Console.WriteLine("Shared tick-rate and item-drop packet code handled correctly");
            game.Exit();
        }
    }
}
