using System.Reflection;
using BaseMod.Client;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Scenes;
using ModForge.Client.World;
using ModForge.Core;
using ModForge.Core.Network;

static class SmoothFluidProbe
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    public static void Run(GameScene scene, GameTime time)
    {
        var chunks = (Dictionary<(int, int, int), Chunk>)typeof(GameScene).GetField("chunks", Private)!.GetValue(scene)!;
        var types = new[] { typeof(ProbeLiquidSource), typeof(ProbeLiquidFlow1), typeof(ProbeLiquidFlow2), typeof(WaterBlock) };
        Chunk Add(int x, int z, byte bx, byte bz, byte type, params BlockData[] extra)
        {
            var chunk = new Chunk(scene, new ChunkData { X = x, Z = z, Size = 16,
                TypeSet = types.Select(t => t.FullName!).ToArray(),
                Blocks = [new BlockData { X = bx, Y = 2, Z = bz, T = type }, .. extra] });
            chunks.Add((x, 0, z), chunk);
            chunk.Update(time);
            return chunk;
        }

        using var a = Add(0, 0, 15, 15, 0);
        // The far block keeps b in the scene when the server removes its fluid.
        using var b = Add(1, 0, 0, 15, 1, new BlockData { X = 8, Y = 10, Z = 8, T = 3 });
        using var c = Add(0, 1, 15, 0, 2);
        using var d = Add(1, 1, 0, 0, 3);
        try
        {
            float source = FluidFlow.SurfaceHeight(0, 2);
            float flow1 = FluidFlow.SurfaceHeight(1, 2);
            float flow2 = FluidFlow.SurfaceHeight(2, 2);
            float average = (source + flow1 + flow2) / 3;
            AssertCorner(a, 15.5f, 15.5f, average);
            AssertCorner(b, 15.5f, 15.5f, average);
            AssertCorner(c, 15.5f, 15.5f, average);
            AssertCorner(d, 15.5f, 15.5f, 0.875f);
            AssertCorner(a, 14.5f, 14.5f, source);
            AssertCorner(a, 15.5f, 14.5f, (source + flow1) / 2);

            c.ApplyUpdate(new(15, 2, 16, "", 0));
            AssertDirty(a);
            AssertDirty(b);
            AssertCorner(a, 15.5f, 15.5f, (source + flow1) / 2);
            AssertCorner(b, 15.5f, 15.5f, (source + flow1) / 2);

            b.ApplyUpdate(new(16, 3, 15, typeof(ProbeLiquidFlow1).FullName!, 20));
            AssertDirty(a);
            AssertCorner(a, 15.5f, 15.5f, 1f);
            AssertCorner(b, 15.5f, 15.5f, 1f);
            AssertCorner(d, 15.5f, 15.5f, 0.875f);
            b.ApplyUpdate(new(16, 3, 15, "", 0));
            AssertCorner(a, 15.5f, 15.5f, (source + flow1) / 2);

            scene.BlockPredictions.ApplyServer(new(16, 2, 15, typeof(ProbeLiquidFlow2).FullName!, 20));
            AssertDirty(a);
            AssertCorner(a, 15.5f, 15.5f, (source + flow2) / 2);
            AssertCorner(b, 15.5f, 15.5f, (source + flow2) / 2);
            AssertSlopedMesh(scene, a, b);
            scene.BlockPredictions.ApplyServer(new(16, 2, 15, "", 0));
            AssertCorner(a, 15.5f, 15.5f, source);

            b.ApplyUpdate(new(16, 2, 15, typeof(ProbeLiquidFlow1).FullName!, 20));
            AssertCorner(a, 15.5f, 15.5f, (source + flow1) / 2);
            typeof(GameScene).GetMethod("ChunkContentsChanged", Private)!.Invoke(scene, [b]);
            chunks.Remove((1, 0, 0));
            AssertDirty(a);
            AssertCorner(a, 15.5f, 15.5f, source);

            a.ApplyUpdate(new(15, 15, 15, typeof(ProbeLiquidSource).FullName!, 20));
            using var above = new Chunk(scene, new ChunkData { Y = 1, Size = 16,
                TypeSet = [typeof(ProbeLiquidFlow1).FullName!],
                Blocks = [new BlockData { X = 15, Y = 0, Z = 15 }] });
            chunks.Add((0, 1, 0), above);
            above.Update(time);
            AssertCorner(a, 15.5f, 15.5f, 1f, 15);
            above.ApplyUpdate(new(15, 16, 15, "", 0));
            AssertDirty(a);
            AssertCorner(a, 15.5f, 15.5f, source, 15);
        }
        finally
        {
            chunks.Clear();
        }
    }

    private static void AssertCorner(Chunk chunk, float x, float z, float height, int y = 2)
    {
        var mesh = typeof(Chunk).GetField("mesh", Private)!.GetValue(chunk)!;
        typeof(ChunkMesh).GetMethod("FlushChanges", Private)!.Invoke(mesh, null);
        var fluid = chunk.OfType<ModForge.Client.Blocks.Block>().Single(b => b.Position.Y == y);
        var p = fluid.Position;
        var corner = typeof(ChunkMesh).GetMethod("FluidCornerHeight", Private)!;
        float actual = (float)corner.Invoke(mesh, [fluid, (int)p.X, (int)p.Y, (int)p.Z,
            x < p.X ? -1 : 1, z < p.Z ? -1 : 1, chunk.Parent])!;
        if (Math.Abs(actual - height) > 0.00001f)
            throw new Exception($"fluid corner ({x},{z}) expected {height}, got {actual}");
    }

    private static void AssertDirty(Chunk chunk)
    {
        var mesh = typeof(Chunk).GetField("mesh", Private)!.GetValue(chunk)!;
        var dirty = (HashSet<(int, int, int)>)typeof(ChunkMesh).GetField("dirtySections", Private)!.GetValue(mesh)!;
        if (dirty.Count == 0) throw new Exception("neighboring fluid mesh was not invalidated");
    }

    private static void AssertSlopedMesh(GameScene scene, Chunk a, Chunk b)
    {
        var device = scene.Game.GraphicsDevice;
        using var target = new RenderTarget2D(device, 256, 256, false, SurfaceFormat.Color, DepthFormat.Depth24);
        using var effect = new BasicEffect(device) { VertexColorEnabled = true, LightingEnabled = false,
            View = Matrix.CreateLookAt(new Vector3(15.5f, 2, 20), new Vector3(15.5f, 2, 15), Vector3.Up),
            Projection = Matrix.CreateOrthographic(3, 2, 0.1f, 20) };
        device.SetRenderTarget(target);
        device.Clear(Color.Black);
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullNone;
        foreach (var chunk in new[] { a, b })
        {
            var mesh = typeof(Chunk).GetField("mesh", Private)!.GetValue(chunk)!;
            var batches = (System.Collections.IDictionary)typeof(ChunkMesh).GetField("batches", Private)!.GetValue(mesh)!;
            foreach (System.Collections.IEnumerable section in batches.Values)
            foreach (var entry in section)
            {
                var batch = ((Texture2D texture, VertexBuffer buffer, int count, bool transparent))entry;
                if (!batch.transparent) continue;
                device.SetVertexBuffer(batch.buffer);
                foreach (var pass in effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    device.DrawPrimitives(PrimitiveType.TriangleList, 0, batch.count / 3);
                }
            }
        }
        var pixels = new Color[256 * 256];
        target.GetData(pixels);
        device.SetRenderTarget(null);
        if (pixels[115 * 256 + 64] == Color.Black || pixels[115 * 256 + 192] != Color.Black ||
            pixels[105 * 256 + 115] != Color.Black || pixels[129 * 256 + 141] == Color.Black)
            throw new Exception("rendered fluid mesh did not slope between source and shallow flow");
    }
}
