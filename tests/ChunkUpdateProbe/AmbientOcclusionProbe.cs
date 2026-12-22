using System.Collections;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client;
using ModForge.Client.Scenes;
using ModForge.Client.World;
using ModForge.Core.Network;

static class AmbientOcclusionProbe
{
    private static readonly BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    public static void Run(ModForge.Client.ModForge game, GameTime time)
    {
        var scene = new GameScene(game);
        var chunks = (Dictionary<(int, int, int), Chunk>)typeof(GameScene)
            .GetField("chunks", PrivateInstance)!.GetValue(scene)!;
        using var target = new RenderTarget2D(game.GraphicsDevice, 128, 128, false, SurfaceFormat.Color, DepthFormat.Depth24);
        using var effect = new BasicEffect(game.GraphicsDevice)
        {
            VertexColorEnabled = true,
            LightingEnabled = false,
            Projection = Matrix.CreateOrthographic(1.4f, 1.4f, 0.1f, 20f)
        };
        var oldTargets = game.GraphicsDevice.GetRenderTargets();
        var oldBlend = game.GraphicsDevice.BlendState;
        var oldDepth = game.GraphicsDevice.DepthStencilState;
        var oldRasterizer = game.GraphicsDevice.RasterizerState;
        try
        {
            CheckLocalSection();
            CheckDiagonalChunks();
        }
        finally
        {
            game.GraphicsDevice.SetRenderTargets(oldTargets);
            game.GraphicsDevice.BlendState = oldBlend;
            game.GraphicsDevice.DepthStencilState = oldDepth;
            game.GraphicsDevice.RasterizerState = oldRasterizer;
        }

        Chunk AddChunk(int x, int z, params BlockData[] blocks)
        {
            var data = new ChunkData
            {
                X = x, Z = z, Size = 16,
                TypeSet = [typeof(BatchedProbeBlock).FullName!],
                Blocks = blocks
            };
            var chunk = new Chunk(scene, data.Serialize());
            chunks.Add((x, 0, z), chunk);
            chunk.Update(time);
            return chunk;
        }

        Color[] RenderFace(Chunk chunk, int x, int y, int z)
        {
            var mesh = (ChunkMesh)typeof(Chunk).GetField("mesh", PrivateInstance)!.GetValue(chunk)!;
            typeof(ChunkMesh).GetMethod("FlushChanges", PrivateInstance)!.Invoke(mesh, null);
            var batches = (IDictionary)typeof(ChunkMesh).GetField("batches", PrivateInstance)!.GetValue(mesh)!;
            int sectionSize = (int)typeof(ChunkMesh).GetField("SectionSize", BindingFlags.Static | BindingFlags.NonPublic)!.GetRawConstantValue()!;
            var section = ((x - (int)chunk.Octree.Bounds.Min.X) / sectionSize,
                (y - (int)chunk.Octree.Bounds.Min.Y) / sectionSize,
                (z - (int)chunk.Octree.Bounds.Min.Z) / sectionSize);
            var entries = (IEnumerable)batches[section]!;
            var device = game.GraphicsDevice;
            device.SetRenderTarget(target);
            device.Clear(Color.Black);
            device.BlendState = BlendState.Opaque;
            device.DepthStencilState = DepthStencilState.Default;
            device.RasterizerState = RasterizerState.CullNone;
            effect.View = Matrix.CreateLookAt(new Vector3(x, y, z + 3), new Vector3(x, y, z), Vector3.Up);
            foreach (var entry in entries)
            {
                var batch = ((Texture2D texture, VertexBuffer buffer, int count, bool transparent))entry;
                if (batch.transparent) continue;
                device.SetVertexBuffer(batch.buffer);
                foreach (var pass in effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    device.DrawPrimitives(PrimitiveType.TriangleList, 0, batch.count / 3);
                }
            }
            var pixels = new Color[128 * 128];
            target.GetData(pixels);
            return pixels;
        }

        static void CheckShadedAndRestored(Color[] original, Color[] shaded, Color[] restored, string context)
        {
            int sample = 64 * 128 + 96;
            if (original[sample].R < 240 || shaded[sample].R >= original[sample].R - 5)
                throw new Exception($"{context}: face was not visibly shaded ({original[sample]} -> {shaded[sample]})");
            if (!original.SequenceEqual(restored))
                throw new Exception($"{context}: removing the occluder did not restore the original face");
        }

        void CheckLocalSection()
        {
            using var chunk = AddChunk(0, 0, new BlockData { X = 7, Y = 5, Z = 7 });
            var original = RenderFace(chunk, 7, 5, 7);
            var update = new BlockInteractionUpdate(8, 5, 8, typeof(BatchedProbeBlock).FullName!, 20);
            chunk.ApplyUpdate(update);
            var shaded = RenderFace(chunk, 7, 5, 7);
            GameSettings.Current.AmbientOcclusion = false;
            typeof(Chunk).GetMethod("RefreshTextureQuality", PrivateInstance)!.Invoke(chunk, null);
            var disabled = RenderFace(chunk, 7, 5, 7);
            if (!original.SequenceEqual(disabled))
                throw new Exception("Disabling ambient occlusion did not remove shading");
            GameSettings.Current.AmbientOcclusion = true;
            typeof(Chunk).GetMethod("RefreshTextureQuality", PrivateInstance)!.Invoke(chunk, null);
            if (!shaded.SequenceEqual(RenderFace(chunk, 7, 5, 7)))
                throw new Exception("Re-enabling ambient occlusion did not restore shading");
            chunk.ApplyUpdate(update with { Type = "", Health = 0 });
            var restored = RenderFace(chunk, 7, 5, 7);
            CheckShadedAndRestored(original, shaded, restored, "cross-section update");
            chunks.Clear();
        }

        void CheckDiagonalChunks()
        {
            using var chunk = AddChunk(0, 0, new BlockData { X = 15, Y = 5, Z = 15 });
            var original = RenderFace(chunk, 15, 5, 15);
            using var diagonal = AddChunk(1, 1, new BlockData { X = 0, Y = 5, Z = 0 });
            var loaded = RenderFace(chunk, 15, 5, 15);
            typeof(GameScene).GetMethod("ChunkContentsChanged", PrivateInstance)!.Invoke(scene, [diagonal]);
            chunks.Remove((1, 0, 1));
            var unloaded = RenderFace(chunk, 15, 5, 15);
            CheckShadedAndRestored(original, loaded, unloaded, "diagonal chunk load/unload");

            chunks.Add((1, 0, 1), diagonal);
            var update = new BlockInteractionUpdate(16, 5, 16, typeof(BatchedProbeBlock).FullName!, 20);
            diagonal.ApplyUpdate(update with { Type = "", Health = 0 });
            RenderFace(chunk, 15, 5, 15);
            diagonal.ApplyUpdate(update);
            var shaded = RenderFace(chunk, 15, 5, 15);
            diagonal.ApplyUpdate(update with { Type = "", Health = 0 });
            var restored = RenderFace(chunk, 15, 5, 15);
            CheckShadedAndRestored(original, shaded, restored, "diagonal chunk update");
            chunks.Clear();
        }
    }
}
