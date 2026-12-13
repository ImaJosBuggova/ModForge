using System.Reflection;
using ModForge.Client;
using ModForge.Client.Blocks;
using ModForge.Client.Mods.Base;
using ModForge.Client.Scenes;
using ModForge.Client.Rendering;
using ModForge.Core.Network;
using ModForge.Server.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

static class Probe
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Main()
    {
        Check(typeof(GrassBlock).Assembly != typeof(Block).Assembly, "Base blocks must be in a separate assembly");
        Check(typeof(BaseWorldGen).Assembly != typeof(ModForge.Server.WorldGen).Assembly,
            "Base generator must be in a separate assembly");
        var baseMods = Path.Combine(Path.GetTempPath(), "modforge-base-" + Guid.NewGuid());
        Directory.CreateDirectory(baseMods);
        File.Copy(typeof(GrassBlock).Assembly.Location, Path.Combine(baseMods, "Base.Client.dll"));
        ModLoader.LoadMods(baseMods);
        Check(ModLoader.Mods.Contains(typeof(GrassBlock).Assembly), "Base client plugin must be loaded from Mods");
        var generator = new BaseWorldGen();
        var generated = new Dictionary<(int, int, int), ModForge.Server.Model.Block>();
        var types = new HashSet<string>();
        for (int chunkX = -2; chunkX <= 2; chunkX++)
        for (int chunkZ = -2; chunkZ <= 2; chunkZ++)
        for (int chunkY = -1; chunkY <= 0; chunkY++)
        {
            var blocks = generator.GetChunkBlocks(chunkX, chunkY, chunkZ);
            var repeat = generator.GetChunkBlocks(chunkX, chunkY, chunkZ);
            Check(blocks.Select(block => (block.X, block.Y, block.Z, block.Type, block.Surface))
                .SequenceEqual(repeat.Select(block => (block.X, block.Y, block.Z, block.Type, block.Surface))),
                "Terrain must be deterministic");
            foreach (var block in blocks)
            {
                generated.Add((chunkX * 16 + block.X, chunkY * 16 + block.Y, chunkZ * 16 + block.Z), block);
                types.Add(block.Type);
                Check(ModLoader.ResolveBlockType(block.Type).FullName == block.Type, "Base block must resolve");
            }
        }

        Check(types.SetEquals(new[] { typeof(GrassBlock).FullName!, typeof(DirtBlock).FullName!, typeof(StoneBlock).FullName! }),
            "Expected grass, dirt and stone");
        Check(generator.GetSpawnPosition() == (0, 1, 0), "Spawn must match server spawn");
        Check(generated[(0, 0, 0)].Type == typeof(GrassBlock).FullName && !generated.ContainsKey((0, 1, 0)),
            "Spawn must be above grass");
        Check(generated.Where(pair => pair.Value.Type == typeof(GrassBlock).FullName)
            .Select(pair => pair.Key.Item2).Distinct().Count() > 2, "Expected varied terrain heights");
        foreach (var (position, block) in generated)
        {
            var (x, y, z) = position;
            if (x <= -32 || x >= 47 || z <= -32 || z >= 47 || y <= -16 || y >= 15) continue;
            bool exposed = !generated.ContainsKey((x, y + 1, z)) || !generated.ContainsKey((x - 1, y, z)) ||
                !generated.ContainsKey((x + 1, y, z)) || !generated.ContainsKey((x, y, z - 1)) ||
                !generated.ContainsKey((x, y, z + 1));
            Check(block.Surface == exposed, $"Incorrect exposure at {position}");
        }

        var temp = Path.Combine(Path.GetTempPath(), "modforge-probe-" + Guid.NewGuid());
        Directory.CreateDirectory(temp);
        try
        {
            File.Copy(Assembly.GetExecutingAssembly().Location, Path.Combine(temp, "Probe.dll"));
            File.Copy(typeof(GrassBlock).Assembly.Location, Path.Combine(temp, "Base.Client.dll"));
            ModLoader.LoadMods(temp);
            Check(ModLoader.ResolveBlockType(typeof(ExternalBlock).FullName!) == typeof(ExternalBlock),
                "External mod block must resolve by full name");
            Check(ModLoader.ResolveBlockType(typeof(ExternalBlock).AssemblyQualifiedName!) == typeof(ExternalBlock),
                "External mod block must resolve by assembly-qualified name");
            Check(ModLoader.ResolveBlockType("Missing.Block") == typeof(StoneBlock), "Missing block fallback");
            Check(ModLoader.ResolveBlockType(typeof(string).AssemblyQualifiedName!) == typeof(StoneBlock),
                "Non-block fallback");

            var wire = new ChunkData
            {
                X = -1, Y = 0, Z = 0, Size = 16,
                TypeSet = [typeof(GrassBlock).FullName!, typeof(ExternalBlock).FullName!, "Missing.Block",
                    typeof(DerivedBasicBlock).FullName!],
                Blocks = [new BlockData { X = 15, T = 0 }, new BlockData { X = 14, T = 1 },
                    new BlockData { X = 13, T = 2 }, new BlockData { X = 12, T = 99 },
                    new BlockData { X = 11, T = 3 }]
            };
            using var game = new ModForge.Client.ModForge();
            var chunk = new ModForge.Client.World.Chunk(new GameObject(game), wire.Serialize());
            var queue = (System.Collections.Concurrent.ConcurrentQueue<Block>)typeof(ModForge.Client.World.Chunk)
                .GetField("blockLoadQueue", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(chunk)!;
            var loaded = queue.ToArray();
            Check(loaded.Length == 5 && loaded[0] is GrassBlock && loaded[1] is ExternalBlock &&
                loaded[2] is StoneBlock && loaded[3] is StoneBlock && loaded[4] is DerivedBasicBlock,
                "Chunk block deserialization");
            Check(loaded[0].Position.X == -1 && loaded[3].Position.X == -4, "Chunk world coordinates");

            game.Scene = new ProbeScene(game, chunk);
            game.Run();
            foreach (var blockType in new[] { typeof(GrassBlock), typeof(DirtBlock), typeof(StoneBlock) })
            {
                var texture = (Texture2D?)blockType.GetField("texture", BindingFlags.NonPublic | BindingFlags.Static)!
                    .GetValue(null);
                Check(texture != null && !texture.IsDisposed, $"{blockType.Name} must render with a generated texture");
            }
            var grass = (Texture2D)typeof(GrassBlock).GetField("texture", BindingFlags.NonPublic | BindingFlags.Static)!
                .GetValue(null)!;
            var pixels = new Color[1];
            grass.GetData(pixels);
            Check(pixels[0] == Color.CornflowerBlue, "Grass must load its optional PNG texture");
        }
        finally
        {
            if (ProbeScene.TexturePath != null) File.Delete(ProbeScene.TexturePath);
            Directory.Delete(temp, true);
            Directory.Delete(baseMods, true);
        }
        Console.WriteLine("Base mod probe passed");
    }
}

public sealed class ExternalBlock(GameObject parent) : Block(parent);

public sealed class DerivedBasicBlock(GameObject parent) : BasicBlock(parent);

public sealed class ProbeScene(ModForge.Client.ModForge game, ModForge.Client.World.Chunk probeChunk) : Scene(game)
{
    private int frames;
    private bool skyChecked;
    public static string? TexturePath { get; private set; }

    public override void Initialize()
    {
        string directory = Path.Combine(Path.GetDirectoryName(typeof(GrassBlock).Assembly.Location)!, "Textures");
        Directory.CreateDirectory(directory);
        string texturePath = Path.Combine(directory, "grass.png");
        using (var stream = new FileStream(texturePath, FileMode.CreateNew))
        {
            TexturePath = texturePath;
            using var texture = new Texture2D(Game.GraphicsDevice, 1, 1);
            texture.SetData(new[] { Color.CornflowerBlue });
            texture.SaveAsPng(stream, 1, 1);
        }
        Add(new GrassBlock(this) { Position = new Vector3(-1, 2, -3) });
        Add(new DirtBlock(this) { Position = new Vector3(0, 2, -3) });
        Add(new StoneBlock(this) { Position = new Vector3(1, 2, -3) });
        Add(probeChunk);
    }

    public override void Update(GameTime gameTime)
    {
        if (++frames == 2)
        {
            var grass = probeChunk.OfType<GrassBlock>().Single();
            var external = probeChunk.OfType<ExternalBlock>().Single();
            var derived = probeChunk.OfType<DerivedBasicBlock>().Single();
            if (Game.Components.Contains(grass) || !Game.Components.Contains(external) || !Game.Components.Contains(derived))
                throw new Exception("Chunk batching changed custom block behavior");
            if (!probeChunk.Octree.Raycast(new Ray(new Vector3(-1, 0, 3), Vector3.Forward), 5, out var selected, out _) || selected != grass)
                throw new Exception("Batched blocks must remain selectable");
        }
        if (frames >= 3) Game.Exit();
    }

    public override void Draw(GameTime gameTime)
    {
        if (skyChecked) return;
        skyChecked = true;
        using var target = new RenderTarget2D(GraphicsDevice, 64, 64);
        using var sky = new SkyRenderer(GraphicsDevice);
        var oldTargets = GraphicsDevice.GetRenderTargets();
        var camera = new ModForge.Client.Camera();
        camera.AspectRatio = 1;
        Color Sample(float pitch, float time)
        {
            GraphicsDevice.SetRenderTarget(target);
            GraphicsDevice.Clear(Color.Magenta);
            camera.Rotation = new Quaternion(pitch, 0, 0, 0);
            sky.Draw(camera, time);
            var pixels = new Color[64 * 64];
            target.GetData(pixels);
            return pixels[32 * 64 + 32];
        }
        var day = Sample(0.65f, 0.5f);
        var night = Sample(0.65f, 0f);
        var below = Sample(-0.65f, 0.5f);
        using var rainTarget = new RenderTarget2D(GraphicsDevice, 320, 240, false,
            SurfaceFormat.Color, DepthFormat.Depth24);
        using var rain = new RainWeatherEffect(GraphicsDevice);
        GraphicsDevice.SetRenderTarget(rainTarget);
        GraphicsDevice.Clear(Color.Black);
        camera.AspectRatio = 4f / 3f;
        camera.Rotation = Quaternion.Identity;
        rain.Update(new GameTime(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)), camera);
        rain.Draw(camera);
        var rainPixels = new Color[320 * 240];
        rainTarget.GetData(rainPixels);
        GraphicsDevice.Clear(Color.Black);
        var sleeperScene = new GameScene(Game);
        sleeperScene.Camera.AspectRatio = 4f / 3f;
        sleeperScene.Camera.Position = new Vector3(0, 1.4f, 4);
        using var sleeper = new ModForge.Client.Player.RemotePlayer(sleeperScene,
            new PlayerStateData { Id = 1, Username = "Sleeper", Transform = new PlayerTransformData() }, true);
        sleeper.Initialize();
        sleeper.Draw(gameTime);
        var sleeperPixels = new Color[320 * 240];
        rainTarget.GetData(sleeperPixels);
        GraphicsDevice.SetRenderTargets(oldTargets);
        if (day.B <= night.B || night.B <= below.B || below.B > 3)
            throw new Exception($"Unexpected sky colors: day={day}, night={night}, below={below}");
        if (!rainPixels.Any(pixel => pixel.R > 0 || pixel.G > 0 || pixel.B > 0))
            throw new Exception("Rain did not render any pixels");
        if (!sleeperPixels.Any(pixel => pixel.R > 0 || pixel.G > 0 || pixel.B > 0))
            throw new Exception("Sleeping player did not render any pixels");
    }
}