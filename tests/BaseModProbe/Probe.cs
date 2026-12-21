using System.Reflection;
using BaseMod.Client;
using BaseMod.Server;
using ModForge.Client;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;
using ModForge.Client.Rendering;
using ModForge.Core.Network;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

static class Probe
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Main(string[] args)
    {
        Check(typeof(GrassBlock).Assembly != typeof(Block).Assembly, "Base blocks must be in a separate assembly");
        Check(typeof(BaseWorldGen).Assembly != typeof(ModForge.Server.WorldGen).Assembly,
            "Base generator must be in a separate assembly");
        if (args.Contains("--biomes-only"))
        {
            BiomeProbe.Run(new BaseWorldGen(), ModForge.Server.BlockRegistry.Create([typeof(BaseWorldGen).Assembly]));
            Console.WriteLine("Base mod biome probe passed");
            return;
        }
        var baseMods = Path.Combine(Path.GetTempPath(), "modforge-base-" + Guid.NewGuid());
        Directory.CreateDirectory(baseMods);
        File.Copy(typeof(GrassBlock).Assembly.Location, Path.Combine(baseMods, "Base.Client.dll"));
        ModLoader.LoadMods(baseMods);
        Check(ModLoader.Mods.Contains(typeof(GrassBlock).Assembly), "Base client plugin must be loaded from Mods");
        Check(ModLoader.ResolveBlockType("ModForge.Client.Mods.Base.StoneBlock") == typeof(StoneBlock),
            "Legacy Base block names must resolve");
        var registry = ModForge.Server.BlockRegistry.Create([typeof(BaseWorldGen).Assembly]);
        Check(registry.TryGetMiningTool("base:axe", out var axe) &&
            axe is BaseMod.Server.Axe && axe.MiningCategory == ModForge.Server.BlockMiningCategory.Wood &&
            axe.MiningDamage > 1 && axe.MaxDurability > 0, "Axe mining tool registration");
        Check(registry.TryGetDurableItem("base:axe", out var durableAxe) &&
            ReferenceEquals(durableAxe, axe), "Axe durable item registration");
        foreach (var (id, type) in new[] { ("base:log", typeof(LogBlock)), ("base:planks", typeof(PlanksBlock)) })
            Check(registry.TryGet(id, out var wood) && wood.BlockType == type.FullName &&
                wood.MiningCategory == ModForge.Server.BlockMiningCategory.Wood,
                $"{id} must be a registered wood block");
        Check(new BaseMod.Client.Axe().MaxDurability == axe.MaxDurability,
            "Client and server axe durability must match");
        var generator = new BaseWorldGen();
        var generated = new Dictionary<(int, int, int), ModForge.Server.Model.Block>();
        var chunkSnapshots = new Dictionary<(int, int, int), (byte, byte, byte, string, bool)[]>();
        var types = new HashSet<string>();
        for (int chunkX = -2; chunkX <= 2; chunkX++)
        for (int chunkZ = -2; chunkZ <= 2; chunkZ++)
        for (int chunkY = -1; chunkY <= 1; chunkY++)
        {
            var blocks = generator.GetChunkBlocks(chunkX, chunkY, chunkZ);
            var repeat = generator.GetChunkBlocks(chunkX, chunkY, chunkZ);
            Check(blocks.Select(block => (block.X, block.Y, block.Z, block.Type, block.Surface))
                .SequenceEqual(repeat.Select(block => (block.X, block.Y, block.Z, block.Type, block.Surface))),
                "Terrain and trees must be deterministic");
            chunkSnapshots.Add((chunkX, chunkY, chunkZ),
                blocks.Select(block => (block.X, block.Y, block.Z, block.Type, block.Surface)).ToArray());
            foreach (var block in blocks)
            {
                generated.Add((chunkX * 16 + block.X, chunkY * 16 + block.Y, chunkZ * 16 + block.Z), block);
                types.Add(block.Type);
                Check(ModLoader.ResolveBlockType(block.Type).FullName == block.Type, "Base block must resolve");
            }
        }
        var reverseGenerator = new BaseWorldGen();
        for (int chunkX = 2; chunkX >= -2; chunkX--)
        for (int chunkZ = 2; chunkZ >= -2; chunkZ--)
        for (int chunkY = 1; chunkY >= -1; chunkY--)
            Check(reverseGenerator.GetChunkBlocks(chunkX, chunkY, chunkZ)
                .Select(block => (block.X, block.Y, block.Z, block.Type, block.Surface))
                .SequenceEqual(chunkSnapshots[(chunkX, chunkY, chunkZ)]),
                $"Generation order changed chunk ({chunkX}, {chunkY}, {chunkZ})");

        Check(new[] { typeof(GrassBlock).FullName!, typeof(DirtBlock).FullName!,
                typeof(StoneBlock).FullName!, typeof(LogBlock).FullName!, typeof(LeavesBlock).FullName! }.All(types.Contains),
            "Expected grass, dirt, stone, logs and leaves");
        Check(generator.GetSpawnPosition() == (0, 1, 0), "Spawn must match server spawn");
        Check(generated[(0, 0, 0)].Type == typeof(GrassBlock).FullName && !generated.ContainsKey((0, 1, 0)),
            "Spawn must be above grass");
        Check(generated.Where(pair => pair.Value.Type == typeof(GrassBlock).FullName)
            .Select(pair => pair.Key.Item2).Distinct().Count() > 2, "Expected varied terrain heights");
        var terrainHeights = generated.Where(pair => pair.Value.Type == typeof(GrassBlock).FullName ||
                pair.Value.Type == typeof(SandBlock).FullName)
            .GroupBy(pair => (pair.Key.Item1, pair.Key.Item3))
            .ToDictionary(group => group.Key, group => group.Max(pair => pair.Key.Item2));
        var trunks = generated.Where(pair => pair.Value.Type == typeof(LogBlock).FullName)
            .GroupBy(pair => (x: pair.Key.Item1, z: pair.Key.Item3))
            .Where(trunk => trunk.Key.x >= -29 && trunk.Key.x <= 44 && trunk.Key.z >= -29 && trunk.Key.z <= 44)
            .ToArray();
        Check(trunks.Length > 0, "Expected trees");
        bool crossesX = false, crossesZ = false;
        foreach (var trunk in trunks)
        {
            var (x, z) = trunk.Key;
            var heights = trunk.Select(pair => pair.Key.Item2).Order().ToArray();
            Check(heights.Length is 4 or 5 && heights[^1] - heights[0] == heights.Length - 1,
                $"Tree trunk at ({x}, {z}) must be contiguous");
            Check(generated.TryGetValue((x, heights[0] - 1, z), out var ground) &&
                ground.Type == typeof(GrassBlock).FullName, $"Tree at ({x}, {z}) must stand on grass");
            int top = heights[^1];
            for (int dy = -2; dy <= 1; dy++)
            for (int dx = -(dy == 1 ? 1 : 2); dx <= (dy == 1 ? 1 : 2); dx++)
            for (int dz = -(dy == 1 ? 1 : 2); dz <= (dy == 1 ? 1 : 2); dz++)
            {
                var position = (x + dx, top + dy, z + dz);
                Check(terrainHeights.TryGetValue((position.Item1, position.Item3), out int terrainHeight),
                    $"Missing terrain column at ({position.Item1}, {position.Item3})");
                if (position.Item2 <= terrainHeight || position.Item2 <= -3) continue;
                string expected = dx == 0 && dz == 0 && dy <= 0
                    ? typeof(LogBlock).FullName! : typeof(LeavesBlock).FullName!;
                Check(generated.TryGetValue(position, out var block) && block.Type == expected,
                    $"Missing tree block at {position}");
                crossesX |= (int)Math.Floor(x / 16.0) != (int)Math.Floor(position.Item1 / 16.0);
                crossesZ |= (int)Math.Floor(z / 16.0) != (int)Math.Floor(position.Item3 / 16.0);
            }
        }
        Check(crossesX && crossesZ, "Expected complete tree crowns across X and Z chunk boundaries");
        for (int first = 0; first < trunks.Length; first++)
        for (int second = first + 1; second < trunks.Length; second++)
            Check(Math.Abs(trunks[first].Key.x - trunks[second].Key.x) >= 5 ||
                Math.Abs(trunks[first].Key.z - trunks[second].Key.z) >= 5, "Tree crowns must not overlap");
        foreach (var (position, block) in generated)
        {
            var (x, y, z) = position;
            if (x <= -32 || x >= 47 || z <= -32 || z >= 47 || y <= -16 || y >= 15) continue;
            if (block.Type == typeof(WaterBlock).FullName || block.Type == typeof(LeavesBlock).FullName)
            {
                Check(block.Surface, "Transparent blocks must be included in snapshots");
                continue;
            }
            bool Open((int, int, int) point) =>
                !generated.TryGetValue(point, out var neighbor) || neighbor.Type == typeof(WaterBlock).FullName ||
                neighbor.Type == typeof(LeavesBlock).FullName;
            bool exposed = Open((x, y + 1, z)) || Open((x - 1, y, z)) ||
                Open((x + 1, y, z)) || Open((x, y, z - 1)) || Open((x, y, z + 1));
            Check(block.Surface == exposed, $"Incorrect exposure at {position}");
        }

        BiomeProbe.Run(generator, registry);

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

            var scene = new ProbeScene(game, chunk);
            game.Scene = scene;
            game.Run();
            foreach (var block in new IChunkBatchedBlock[] { scene.Grass, scene.Dirt, scene.Stone })
            {
                var texture = block.GetChunkTexture();
                Check(texture != null && !texture.IsDisposed, $"{block.GetType().Name} must render with a texture");
            }
            var grass = scene.Grass.GetChunkTexture();
            var pixels = new Color[1];
            grass.GetData(pixels);
            Check(pixels[0] == Color.CornflowerBlue, "New texture override must take precedence");
            scene.Stone.GetChunkTexture().GetData(pixels);
            Check(pixels[0] == Color.HotPink, "Block texture must load from Assets/Textures/Blocks");
            scene.Dirt.GetChunkTexture().GetData(pixels);
            Check(pixels[0] == Color.YellowGreen, "Legacy texture override must still load");
        }
        finally
        {
            foreach (string texturePath in ProbeScene.TexturePaths) File.Delete(texturePath);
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
    public static List<string> TexturePaths { get; } = [];
    public GrassBlock Grass { get; private set; } = null!;
    public DirtBlock Dirt { get; private set; } = null!;
    public StoneBlock Stone { get; private set; } = null!;

    public override void Initialize()
    {
        string modDirectory = Path.GetDirectoryName(typeof(GrassBlock).Assembly.Location)!;
        string textures = Path.Combine(modDirectory, "Assets", "Textures");
        string legacyTextures = Path.Combine(modDirectory, "Textures");
        void WriteTexture(string directory, string name, Color color)
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, name + ".png");
            using var stream = new FileStream(path, FileMode.CreateNew);
            TexturePaths.Add(path);
            using var texture = new Texture2D(Game.GraphicsDevice, 1, 1);
            texture.SetData(new[] { color });
            texture.SaveAsPng(stream, 1, 1);
        }
        WriteTexture(legacyTextures, "grass", Color.Red);
        WriteTexture(legacyTextures, "dirt", Color.YellowGreen);
        WriteTexture(textures, "grass", Color.CornflowerBlue);
        WriteTexture(Path.Combine(textures, "Blocks"), "stone", Color.HotPink);
        Add(Grass = new GrassBlock(this) { Position = new Vector3(-1, 2, -3) });
        Add(Dirt = new DirtBlock(this) { Position = new Vector3(0, 2, -3) });
        Add(Stone = new StoneBlock(this) { Position = new Vector3(1, 2, -3) });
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
        var horizon = Sample(0f, 0.5f);
        var nightBelow = Sample(-0.65f, 0f);
        var nightHorizon = Sample(0f, 0f);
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
        using var sleeper = new ModForge.Client.Entities.RemotePlayer(sleeperScene,
            new PlayerStateData { Id = 1, Username = "Sleeper", Transform = new PlayerTransformData() }, true);
        sleeper.Initialize();
        sleeper.Draw(gameTime);
        var sleeperPixels = new Color[320 * 240];
        rainTarget.GetData(sleeperPixels);
        GraphicsDevice.SetRenderTargets(oldTargets);
        if (day.B <= night.B || below.B < 100 || Math.Abs(below.B - horizon.B) > 10 ||
            nightBelow.B == 0 || Math.Abs(nightBelow.B - nightHorizon.B) > 10)
            throw new Exception($"Unexpected sky colors: day={day}, night={night}, below={below}, horizon={horizon}, nightBelow={nightBelow}, nightHorizon={nightHorizon}");
        if (!rainPixels.Any(pixel => pixel.R > 0 || pixel.G > 0 || pixel.B > 0))
            throw new Exception("Rain did not render any pixels");
        if (!sleeperPixels.Any(pixel => pixel.R > 0 || pixel.G > 0 || pixel.B > 0))
            throw new Exception("Sleeping player did not render any pixels");
    }
}