using System.Diagnostics;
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
        game.Exit();
    }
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
        Console.WriteLine($"49 chunks shadow pass: night={night:F1}ms dawn={dawn:F1}ms day={day:F1}ms");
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
