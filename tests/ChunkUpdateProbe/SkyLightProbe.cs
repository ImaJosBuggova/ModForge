using System.Reflection;
using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;
using ModForge.Client.World;
using ModForge.Core.Network;

static class SkyLightProbe
{
    public static void Run(ModForge.Client.ModForge game)
    {
        var type = typeof(Chunk).Assembly.GetType("ModForge.Client.World.SkyLightField")!;
        var calculate = type.GetMethod("Calculate", BindingFlags.Static | BindingFlags.NonPublic)!;
        byte[] Field((int x, int y, int z) section, Func<int, int, int, bool> opaque,
            Func<int, int, int, bool> exposed) =>
            (byte[])calculate.Invoke(null, [section, opaque, exposed])!;
        static byte At(byte[] field, int x, int y, int z) => field[(y * 8 + z) * 8 + x];

        bool Tunnel(int x, int y, int z) => x >= 0 && (y != 0 || z != 0);
        bool Sky(int x, int y, int z) => x < 0;
        var light = Field((0, 0, 0), Tunnel, Sky);
        for (int x = 0; x < 8; x++)
            if (At(light, x, 0, 0) != 8 - x)
                throw new Exception($"Skylight did not fade along the cave at {x}");
        var blocked = Field((0, 0, 0), (x, y, z) => Tunnel(x, y, z) || (x == 3 && y == 0 && z == 0), Sky);
        if (At(blocked, 2, 0, 0) == 0 || At(blocked, 4, 0, 0) != 0)
            throw new Exception("Skylight passed through a wall");
        var negative = Field((-1, 0, 0), Tunnel, Sky);
        if (At(negative, 7, 0, 0) != 9)
            throw new Exception("Skylight failed at a negative section boundary");
        var closed = Field((0, 0, 0), (_, _, _) => false, (_, _, _) => false);
        if (closed.Any(value => value != 0)) throw new Exception("Enclosed cave has skylight");

        var lightingType = typeof(Chunk).Assembly.GetType("ModForge.Client.World.ClientLighting")!;
        var lighting = Activator.CreateInstance(lightingType, new GameScene(game))!;
        var add = lightingType.GetMethod("Add")!;
        var remove = lightingType.GetMethod("Remove")!;
        var invalidate = lightingType.GetMethod("InvalidateSky")!;
        var illuminate = lightingType.GetMethod("Illuminate")!;
        Color Sample(int x, float daylight = 1) =>
            (Color)illuminate.Invoke(lighting, [Color.White, new Vector3(x, 0, 0), daylight])!;
        var parent = new GameObject(game);
        Block opening = null!;
        for (int x = 0; x <= 16; x++)
        for (int z = -8; z <= 8; z++)
        {
            var roof = new ProbeBlock(parent) { Position = new Vector3(x, 1, z) };
            add.Invoke(lighting, [roof]);
            if (x == 7 && z == 0) opening = roof;
        }
        var entrance = Sample(0);
        var deeper = Sample(7);
        if (entrance.R <= deeper.R || deeper.R >= Sample(-1).R || Sample(0, 0.2f).R >= entrance.R)
            throw new Exception("Client skylight does not fade or follow daylight");
        remove.Invoke(lighting, [opening]);
        invalidate.Invoke(lighting, [(0, 0, 0)]);
        if (Sample(7).R <= deeper.R)
            throw new Exception("Skylight did not update after opening the roof");
        var torch = new ProbeLightBlock(parent) { Position = new Vector3(7, 0, 0) };
        add.Invoke(lighting, [torch]);
        var lit = Sample(7, 0.2f);
        var sampleMethod = lightingType.GetMethod("IlluminateSample", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var sample = sampleMethod.Invoke(lighting, [Color.White, new Vector3(7, 0, 0), 0.2f])!;
        var sourcePosition = (Vector3)sample.GetType().GetProperty("SourcePosition")!.GetValue(sample)!;
        var sourceColor = (Vector3)sample.GetType().GetProperty("SourceColor")!.GetValue(sample)!;
        if (sourcePosition != torch.Position || sourceColor != Vector3.One)
            throw new Exception("Local specular sample did not preserve the source position and strength");
        var sourceRadius = (float)sample.GetType().GetProperty("SourceRadius")!.GetValue(sample)!;
        if (sourceRadius != torch.Light.Radius)
            throw new Exception("Local specular sample did not preserve the source radius");
        remove.Invoke(lighting, [torch]);
        if (lit.R <= Sample(7, 0.2f).R)
            throw new Exception("Torch did not combine with skylight");
        var removedSample = sampleMethod.Invoke(lighting, [Color.White, new Vector3(7, 0, 0), 0.2f])!;
        if ((Vector3)removedSample.GetType().GetProperty("SourceColor")!.GetValue(removedSample)! != Vector3.Zero)
            throw new Exception("Removed lights still produce specular samples");
        var colored = new ColoredLightBlock(parent) { Position = new Vector3(7, 0, 0) };
        add.Invoke(lighting, [colored]);
        var coloredSample = sampleMethod.Invoke(lighting, [Color.White, new Vector3(9, 0, 0), 0.2f])!;
        var coloredValue = (Vector3)coloredSample.GetType().GetProperty("SourceColor")!.GetValue(coloredSample)!;
        var rgb = colored.Light.Color.ToVector3();
        var expectedLinear = new Vector3(MathF.Pow(rgb.X, 2.2f), MathF.Pow(rgb.Y, 2.2f),
            MathF.Pow(rgb.Z, 2.2f)) * colored.Light.Intensity;
        if (Vector3.Distance(coloredValue, expectedLinear) > 0.0001f ||
            (float)coloredSample.GetType().GetProperty("SourceRadius")!.GetValue(coloredSample)! != colored.Light.Radius)
            throw new Exception("Colored light intensity or radius was lost before reaching the shader");
        remove.Invoke(lighting, [colored]);

        var scene = new GameScene(game);
        typeof(GameScene).GetField("lighting", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(scene, lighting);
        var lightAt = typeof(GameScene).GetMethod("LightAt", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var lod = typeof(GameScene).GetMethod("LightingSampleSize", BindingFlags.Static | BindingFlags.NonPublic)!;
        int Size((int, int, int) chunk, (int, int, int) center, int radius) =>
            (int)lod.Invoke(null, [chunk, center, radius])!;
        if (Size((2, 0, 0), (0, 0, 0), 12) != 1 ||
            Size((3, 0, 0), (0, 0, 0), 12) != 2 ||
            Size((0, -6, 0), (0, 0, 0), 12) != 4 ||
            Size((0, 0, 9), (0, 0, 0), 12) != 8 ||
            Size((-12, 0, 0), (0, 0, 0), 12) != 16 ||
            Size((2, 0, 0), (0, 0, 0), 2) != 16 ||
            Size((0, 0, 20), (0, 0, 0), 20) != 16)
            throw new Exception("Lighting LOD did not follow the 3D render radius");
        for (int radius = 2; radius <= 20; radius++)
        {
            int previous = 1;
            for (int distance = 0; distance <= radius; distance++)
            {
                int size = Size((-distance, 0, 0), (0, 0, 0), radius);
                if (size < previous || size > 16)
                    throw new Exception($"Lighting LOD regressed at distance {distance}, radius {radius}");
                previous = size;
            }
            if (previous != 16) throw new Exception($"Lighting LOD did not reach a whole chunk at radius {radius}");
        }
        typeof(GameScene).GetField("lightCenter", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(scene, (20, 0, 0));
        typeof(GameScene).GetField("lightRadius", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(scene, 2);
        var distant = (Color)lightAt.Invoke(scene, [Color.White, new Vector3(0, 0, 0)])!;
        if (distant.R >= ((Color)lightAt.Invoke(scene, [Color.White, new Vector3(-1, 0, 0)])!).R)
            throw new Exception("Lighting was disabled beyond the previous light distance");

        var wallScene = new GameScene(game);
        var wallLighting = Activator.CreateInstance(lightingType, wallScene)!;
        typeof(GameScene).GetField("lighting", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(wallScene, wallLighting);
        var chunks = (Dictionary<(int, int, int), Chunk>)typeof(GameScene)
            .GetField("chunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(wallScene)!;
        using var wallChunk = new Chunk(wallScene, new ChunkData
        {
            Size = 16, TypeSet = [typeof(ProbeBlock).FullName!, typeof(BatchedProbeBlock).FullName!],
            Blocks = [new BlockData { X = 5, Y = 1, Z = 1 },
                new BlockData { X = 8, Y = 1, Z = 1, T = 1 }]
        });
        chunks.Add((0, 0, 0), wallChunk);
        var wallTorch = new ProbeLightBlock(parent) { Position = new Vector3(2, 1, 1) };
        add.Invoke(wallLighting, [wallTorch]);
        wallChunk.Update(new GameTime());
        Vector3 LocalColor()
        {
            var value = sampleMethod.Invoke(wallLighting, [Color.White, new Vector3(7, 1, 1), 0.2f])!;
            return (Vector3)value.GetType().GetProperty("SourceColor")!.GetValue(value)!;
        }
        if (LocalColor() != Vector3.Zero) throw new Exception("Local specular light passed through a wall");
        wallChunk.ApplyUpdate(new BlockInteractionUpdate(5, 1, 1, "", 0));
        if (LocalColor() == Vector3.Zero) throw new Exception("Removing the wall did not reveal the local light");
        var mesh = typeof(Chunk).GetField("mesh", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(wallChunk)!;
        var flush = typeof(ChunkMesh).GetMethod("FlushChanges", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var lightSections = (HashSet<(int, int, int)>)typeof(ChunkMesh)
            .GetField("sectionsWithLocalLight", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(mesh)!;
        flush.Invoke(mesh, null);
        if (lightSections.Count == 0) throw new Exception("Terrain mesh did not receive local-light samples");
        remove.Invoke(wallLighting, [wallTorch]);
        typeof(Chunk).GetMethod("InvalidateLighting", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(wallChunk, null);
        flush.Invoke(mesh, null);
        if (lightSections.Count != 0) throw new Exception("Terrain mesh retained a removed light");
        var skySections = (System.Collections.IDictionary)lightingType
            .GetField("skySections", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(wallLighting)!;
        var sentinelKey = (0, 0, 0);
        var sentinel = new byte[512];
        skySections[sentinelKey] = sentinel;
        wallChunk.ApplyUpdate(new BlockInteractionUpdate(7, 1, 1, typeof(ProbePlant).FullName!, 1));
        flush.Invoke(mesh, null);
        wallChunk.ApplyUpdate(new BlockInteractionUpdate(7, 1, 1, "", 0));
        if (!ReferenceEquals(skySections[sentinelKey], sentinel))
            throw new Exception("Transparent plant removal invalidated skylight");
        var dirty = (HashSet<(int, int, int)>)typeof(ChunkMesh)
            .GetField("dirtySections", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(mesh)!;
        if (dirty.Count != 1) throw new Exception($"Plant removal dirtied {dirty.Count} sections instead of one");
        flush.Invoke(mesh, null);
        wallChunk.ApplyUpdate(new BlockInteractionUpdate(7, 1, 1, "", 0));
        if (dirty.Count != 0) throw new Exception("Repeated removal invalidated an unchanged mesh");
    }

    private sealed class ProbeLightBlock(GameObject parent) : Block(parent)
    {
        public override bool IsTransparent => true;
        public override LightSource Light => new ProbeLight();
    }

    private sealed class ProbeLight : LightSource;

    private sealed class ColoredLightBlock(GameObject parent) : Block(parent)
    {
        public override bool IsTransparent => true;
        public override LightSource Light => new ColoredLight();
    }

    private sealed class ColoredLight : LightSource
    {
        public override Color Color => new(255, 100, 25);
        public override float Intensity => 2f;
        public override float Radius => 6f;
    }
}

[ChunkBatched]
public sealed class ProbePlant(GameObject parent) : Block(parent), IChunkBatchedBlock, ICrossedPlantBlock
{
    private static Microsoft.Xna.Framework.Graphics.Texture2D texture;
    public override bool IsTransparent => true;
    public override bool IsSolid => false;
    public override bool IsCutout => true;
    public Microsoft.Xna.Framework.Graphics.Texture2D GetChunkTexture() =>
        texture ??= new Microsoft.Xna.Framework.Graphics.Texture2D(GraphicsDevice, 1, 1);
}
