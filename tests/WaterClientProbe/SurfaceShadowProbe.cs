using System.Collections;
using System.Reflection;
using BaseMod.Client;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;
using ModForge.Client.World;
using ModForge.Core.Network;

static class SurfaceShadowProbe
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    public static void Run(ModForge.Client.ModForge game, GameScene scene, GameTime time)
    {
        var device = game.GraphicsDevice;
        var targets = device.GetRenderTargets();
        var viewport = device.Viewport;
        var blend = device.BlendState;
        var depth = device.DepthStencilState;
        var rasterizer = device.RasterizerState;
        var cameraPosition = scene.Camera.Position;
        var cameraRotation = scene.Camera.Rotation;
        var fieldOfView = scene.Camera.FieldOfView;
        var chunks = (Dictionary<(int, int, int), Chunk>)typeof(GameScene).GetField("chunks", Private)!.GetValue(scene)!;
        var shadows = GameSettings.Current.SunShadows;
        using var target = new RenderTarget2D(device, 256, 256, false, SurfaceFormat.Color, DepthFormat.Depth24);
        try
        {
            CheckWater();
            CheckFluidLevels();
            CheckPrediction();
            SmoothFluidProbe.Run(scene, time);
            CheckShadows();
        }
        finally
        {
            GameSettings.Current.SunShadows = shadows;
            chunks.Clear();
            scene.Camera.Position = cameraPosition;
            scene.Camera.Rotation = cameraRotation;
            scene.Camera.FieldOfView = fieldOfView;
            device.SetRenderTargets(targets);
            device.Viewport = viewport;
            device.BlendState = blend;
            device.DepthStencilState = depth;
            device.RasterizerState = rasterizer;
        }

        void CheckPrediction()
        {
            var loaded = (HashSet<(int, int, int)>)typeof(GameScene).GetField("loadedChunks", Private)!.GetValue(scene)!;
            var predictor = typeof(GameScene).GetField("fluidPrediction", Private)!.GetValue(scene)!;
            var tick = predictor.GetType().GetMethod("Update")!;
            var key = (5, 0, 0);
            loaded.Add(key);
            var data = new ChunkData { X = key.Item1, Size = 16,
                TypeSet = [typeof(ProbeLiquidSource).FullName!, typeof(StoneBlock).FullName!],
                Blocks = [new BlockData { X = 8, Y = 2, Z = 8 },
                    new BlockData { X = 8, Y = 0, Z = 8, T = 1 }] };
            using var chunk = new Chunk(scene, data);
            chunks.Add(key, chunk);
            chunk.Update(time);
            tick.Invoke(predictor, [0.2]);
            var falling = (88, 1, 8);
            if (chunk.SingleOrDefault(block => block is ProbeLiquidFlow1) is not ProbeLiquidFlow1)
                throw new Exception("client did not predict reflected fluid falling");
            scene.BlockPredictions.ApplyServer(new(falling.Item1, falling.Item2, falling.Item3,
                typeof(StoneBlock).FullName!, 20));
            tick.Invoke(predictor, [0.2]);
            if (!chunk.OfType<ProbeLiquidFlow1>().Any(block => block.Position.Y == 2))
                throw new Exception("client did not predict supported horizontal flow");
            tick.Invoke(predictor, [3.1]);
            if (chunk.OfType<ProbeLiquidFlow1>().Any() ||
                !chunk.OfType<StoneBlock>().Any(block => block.Position == new Vector3(88, 1, 8)))
                throw new Exception("fluid prediction did not roll back or preserve server correction");
            scene.BlockPredictions.ApplyServer(new(91, 4, 8, typeof(ProbeLiquidSource).FullName!, 20));
            tick.Invoke(predictor, [0.2]);
            if (!chunk.OfType<ProbeLiquidFlow1>().Any(block => block.Position == new Vector3(91, 3, 8)))
                throw new Exception("newly confirmed source did not predict falling fluid");
            scene.BlockPredictions.ApplyServer(new(91, 3, 8, typeof(ProbeLiquidFlow1).FullName!, 20));
            tick.Invoke(predictor, [3.1]);
            if (!chunk.OfType<ProbeLiquidFlow1>().Any(block => block.Position == new Vector3(91, 3, 8)))
                throw new Exception("confirmed fluid was rolled back after timeout");
            chunks.Remove(key);
            loaded.Remove(key);
            predictor.GetType().GetMethod("ForgetChunk")!.Invoke(predictor, [key]);
        }

        Chunk Add(int x, params BlockData[] blocks)
        {
            var data = new ChunkData { X = x, Size = 16,
                TypeSet = [typeof(WaterBlock).FullName!, typeof(StoneBlock).FullName!], Blocks = blocks };
            var chunk = new Chunk(scene, data.Serialize());
            chunks.Add((x, 0, 0), chunk);
            do chunk.Update(time); while (!chunk.IsReady);
            return chunk;
        }

        void CheckFluidLevels()
        {
            using var chunk = Add(0, new BlockData { X = 15, Y = 1, Z = 1 });
            using var effect = new BasicEffect(device) { VertexColorEnabled = true, LightingEnabled = false,
                View = Matrix.CreateLookAt(new Vector3(20, 1, 1), new Vector3(15, 1, 1), Vector3.Up),
                Projection = Matrix.CreateOrthographic(1.4f, 1.4f, 0.1f, 20f) };
            Color[] Render(string type)
            {
                chunk.ApplyUpdate(new(15, 1, 1, type, 20));
                var mesh = typeof(Chunk).GetField("mesh", Private)!.GetValue(chunk)!;
                typeof(ChunkMesh).GetMethod("FlushChanges", Private)!.Invoke(mesh, null);
                var batches = (IDictionary)typeof(ChunkMesh).GetField("batches", Private)!.GetValue(mesh)!;
                device.SetRenderTarget(target);
                device.Clear(Color.Black);
                device.BlendState = BlendState.Opaque;
                device.DepthStencilState = DepthStencilState.Default;
                device.RasterizerState = RasterizerState.CullNone;
                foreach (IEnumerable section in batches.Values)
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
                var pixels = new Color[256 * 256];
                target.GetData(pixels);
                return pixels;
            }
            var source = Render(typeof(WaterBlock).FullName!);
            var flow = Render(typeof(WaterFlow1Block).FullName!);
            var shallow = Render(typeof(WaterFlow7Block).FullName!);
            if (source[65 * 256 + 128] == Color.Black || flow[65 * 256 + 128] != Color.Black ||
                flow[128 * 256 + 128] == Color.Black || shallow[128 * 256 + 128] != Color.Black ||
                shallow[210 * 256 + 128] == Color.Black)
                throw new Exception("fluid surface did not drop as flow level increased");
            var direction = ModForge.Core.FluidFlow.Direction(1, 0, 2, null, null);
            var rotate = typeof(ChunkMesh).GetMethod("FluidTextureCoordinate", BindingFlags.Static | BindingFlags.NonPublic)!;
            var west = (Vector2)rotate.Invoke(null, [new Vector2(0, 0.5f), direction])!;
            var east = (Vector2)rotate.Invoke(null, [new Vector2(1, 0.5f), direction])!;
            if (east.Y <= west.Y)
                throw new Exception("fluid texture did not follow the horizontal flow direction");
            chunks.Clear();
        }

        void CheckWater()
        {
            using var left = Add(0, new BlockData { X = 15, Y = 1, Z = 1 },
                new BlockData { X = 15, Y = 2, Z = 1 });
            using var right = Add(1, new BlockData { X = 0, Y = 1, Z = 1 });
            using var effect = new BasicEffect(device) { VertexColorEnabled = true, LightingEnabled = false,
                View = Matrix.CreateLookAt(new Vector3(20, 1, 1), new Vector3(15, 1, 1), Vector3.Up),
                Projection = Matrix.CreateOrthographic(1.4f, 1.4f, 0.1f, 20f) };
            Color[] Render()
            {
                var mesh = typeof(Chunk).GetField("mesh", Private)!.GetValue(left)!;
                typeof(ChunkMesh).GetMethod("FlushChanges", Private)!.Invoke(mesh, null);
                var batches = (IDictionary)typeof(ChunkMesh).GetField("batches", Private)!.GetValue(mesh)!;
                device.SetRenderTarget(target);
                device.Clear(Color.Black);
                device.BlendState = BlendState.Opaque;
                device.DepthStencilState = DepthStencilState.Default;
                device.RasterizerState = RasterizerState.CullCounterClockwise;
                foreach (IEnumerable section in batches.Values)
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
                var pixels = new Color[256 * 256];
                target.GetData(pixels);
                return pixels;
            }
            var joined = Render();
            int upperStrip = 48 * 256 + 128;
            int lowerSide = 92 * 256 + 128;
            if (joined[upperStrip] != Color.Black || joined[lowerSide] != Color.Black)
                throw new Exception($"shared fluid face across chunks visible: {joined[upperStrip]}, {joined[lowerSide]}");
            right.ApplyUpdate(new(16, 2, 1, typeof(WaterBlock).FullName!, 20));
            var level = Render();
            if (level[upperStrip] != Color.Black)
                throw new Exception("shared fluid face appeared when neighboring column filled");
            right.ApplyUpdate(new(16, 2, 1, "", 0));
            if (Render()[upperStrip] != Color.Black)
                throw new Exception("shared fluid face appeared after removal");
            right.ApplyUpdate(new(16, 1, 1, "", 0));
            left.ApplyUpdate(new(15, 2, 1, "", 0));
            var exposed = Render();
            if (exposed[upperStrip] != Color.Black || exposed[lowerSide] == Color.Black)
                throw new Exception("exposed fluid was not lowered by one eighth");
            left.ApplyUpdate(new(15, 2, 1, typeof(WaterBlock).FullName!, 20));
            if (Render()[upperStrip] == Color.Black)
                throw new Exception("covered fluid did not retain full height");
            right.ApplyUpdate(new(16, 1, 1, typeof(StoneBlock).FullName!, 20));
            if (Render()[lowerSide] != Color.Black)
                throw new Exception("fluid side was drawn against adjacent solid");
            left.ApplyUpdate(new(15, 2, 1, typeof(StoneBlock).FullName!, 20));
            right.ApplyUpdate(new(16, 1, 1, "", 0));
            Render();
            var mesh = typeof(Chunk).GetField("mesh", Private)!.GetValue(left)!;
            var batches = (IDictionary)typeof(ChunkMesh).GetField("batches", Private)!.GetValue(mesh)!;
            int waterVertices = 0;
            foreach (IEnumerable section in batches.Values)
            foreach (var entry in section)
            {
                var batch = ((Texture2D texture, VertexBuffer buffer, int count, bool transparent))entry;
                if (batch.transparent) waterVertices += batch.count;
            }
            if (waterVertices != 36)
                throw new Exception("lowered water under a solid block lost its exposed top face");
            chunks.Clear();
        }

        void CheckShadows()
        {
            var blocks = (from x in Enumerable.Range(0, 16)
                          from z in Enumerable.Range(0, 16)
                          select new BlockData { X = (byte)x, Y = 1, Z = (byte)z, T = 1 }).ToList();
            blocks.Add(new BlockData { X = 8, Y = 4, Z = 8, T = 1 });
            using var chunk = Add(0, blocks.ToArray());
            scene.Camera.Position = new Vector3(8, 10, 21);
            scene.Camera.Rotation = new Quaternion(-0.55f, 0, 0, 0);
            scene.Camera.AspectRatio = 1;
            scene.Camera.FieldOfView = 0.9f;
            scene.ViewFrustum.Matrix = scene.Camera.View * scene.Camera.Projection;
            var renderer = typeof(GameScene).GetProperty("SunShadows", Private)!.GetValue(scene)!;
            var renderMap = renderer.GetType().GetMethod("Render")!;
            Color[] Render(float sunTime, bool enabled)
            {
                var mesh = typeof(Chunk).GetField("mesh", Private)!.GetValue(chunk)!;
                typeof(ChunkMesh).GetMethod("FlushChanges", Private)!.Invoke(mesh, null);
                GameSettings.Current.SunShadows = enabled;
                renderMap.Invoke(renderer, [chunks.Values, scene.Camera, sunTime, time]);
                // Rebind so consecutive renders do not reuse the previous depth buffer.
                device.SetRenderTarget(null);
                device.SetRenderTarget(target);
                device.DepthStencilState = DepthStencilState.Default;
                device.Clear(Color.Magenta);
                device.BlendState = BlendState.Opaque;
                device.RasterizerState = RasterizerState.CullCounterClockwise;
                chunk.Draw(time);
                var pixels = new Color[256 * 256];
                target.GetData(pixels);
                return pixels;
            }
            var baseline = Render(0.375f, false);
            var stoneTexture = chunk.OfType<StoneBlock>().First().GetChunkTexture();
            var stoneNormal = ModForge.Client.Rendering.NormalMaps.Get(stoneTexture)
                ?? throw new Exception("stone normal map was not loaded");
            var stoneSpecular = ModForge.Client.Rendering.SpecularMaps.Get(stoneTexture)
                ?? throw new Exception("stone specular map was not loaded");
            using (var metal = new Texture2D(device, 1, 1))
            {
                metal.SetData([new Color(90, 255, 128)]);
                try
                {
                    ModForge.Client.Rendering.SpecularMaps.Register(stoneTexture, metal);
                    var metallic = Render(0.375f, false);
                    int materialPixels = baseline.Zip(metallic).Count(pair =>
                        pair.First != Color.Magenta && Math.Abs(pair.First.R - pair.Second.R) > 5);
                    if (materialPixels < 10)
                        throw new Exception($"specular map did not affect the chunk with shadows disabled: {materialPixels} pixels");
                }
                finally { ModForge.Client.Rendering.SpecularMaps.Register(stoneTexture, stoneSpecular); }
            }
            using (var flatNormal = new Texture2D(device, 1, 1))
            {
                flatNormal.SetData([new Color(128, 128, 255)]);
                ModForge.Client.Rendering.NormalMaps.Register(stoneTexture, flatNormal);
                var flat = Render(0.375f, false);
                ModForge.Client.Rendering.NormalMaps.Register(stoneTexture, stoneNormal);
                int reliefPixels = baseline.Zip(flat).Count(pair =>
                    pair.First != Color.Magenta && Math.Abs(pair.First.R - pair.Second.R) > 3);
                if (reliefPixels < 10)
                    throw new Exception($"normal map did not affect the chunk with shadows disabled: {reliefPixels} pixels");
            }
            var morning = Render(0.375f, true);
            var afternoon = Render(0.625f, true);
            Color[] RenderFrame(bool clearDepthAfterShadow)
            {
                device.SetRenderTarget(target);
                device.Clear(Color.Magenta);
                GameSettings.Current.SunShadows = true;
                renderMap.Invoke(renderer, [chunks.Values, scene.Camera, 0.375f, time]);
                if (clearDepthAfterShadow)
                    device.Clear(ClearOptions.DepthBuffer, Color.Black, 1f, 0);
                device.BlendState = BlendState.Opaque;
                device.DepthStencilState = DepthStencilState.Default;
                device.RasterizerState = RasterizerState.CullCounterClockwise;
                chunk.Draw(time);
                var pixels = new Color[256 * 256];
                target.GetData(pixels);
                return pixels;
            }
            var frame = RenderFrame(false);
            var cleanFrame = RenderFrame(true);
            int depthDifference = frame.Zip(cleanFrame).Count(pair => pair.First != pair.Second);
            if (depthDifference > 10)
                throw new Exception($"Shadow pass corrupted the main depth buffer: {depthDifference} pixels");
            int morningPixels = 0, afternoonPixels = 0, moved = 0;
            for (int i = 0; i < baseline.Length; i++)
            {
                bool a = baseline[i] != Color.Magenta && morning[i].R + 12 < baseline[i].R;
                bool b = baseline[i] != Color.Magenta && afternoon[i].R + 12 < baseline[i].R;
                if (a) morningPixels++;
                if (b) afternoonPixels++;
                if (a != b) moved++;
            }
            if (morningPixels < 10 || afternoonPixels < 10 || moved < 10)
            {
                var map = (RenderTarget2D)renderer.GetType().GetField("map", Private)!.GetValue(renderer)!;
                var mapPixels = new Color[map.Width * map.Height];
                map.GetData(mapPixels);
                throw new Exception($"sun shadows missing or stationary: {morningPixels}, {afternoonPixels}, {moved}; visible {baseline.Count(c => c != Color.Magenta)}, diff {baseline.Zip(morning).Count(p => p.First != p.Second)}, map {mapPixels.Count(c => c != Color.White)}");
            }
            int softEdge = baseline.Zip(morning).Count(pair =>
                pair.First != Color.Magenta && pair.First.R > 35 &&
                pair.Second.R > pair.First.R * 0.5f && pair.Second.R < pair.First.R * 0.9f);
            if (softEdge < 10)
                throw new Exception($"Shadow edges have no filtered transition: {softEdge} pixels");

            var extraCasters = new List<BlockInteractionUpdate>();
            foreach (int x in new[] { 2, 5, 8, 11, 14 })
            foreach (int z in new[] { 2, 5, 8, 11, 14 })
            {
                if (x == 8 && z == 8) continue;
                var caster = new BlockInteractionUpdate(x, 4, z, typeof(StoneBlock).FullName!, 20);
                extraCasters.Add(caster);
                chunk.ApplyUpdate(caster);
            }
            var previousSunFrame = Render(0.375f, true);
            int largestStep = 0;
            for (int step = 1; step <= 16; step++)
            {
                var nextSunFrame = Render(0.375f + step * 0.000002f, true);
                int changed = previousSunFrame.Zip(nextSunFrame).Count(pair =>
                    Math.Abs(pair.First.R - pair.Second.R) > 3);
                largestStep = Math.Max(largestStep, changed);
                previousSunFrame = nextSunFrame;
            }
            Console.WriteLine($"Sun shadow temporal step: {largestStep} pixels");
            if (largestStep > 8)
                throw new Exception($"Shadow changed abruptly as the sun moved: {largestStep} pixels");
            foreach (var caster in extraCasters) chunk.ApplyUpdate(caster with { Type = "", Health = 0 });

            var originalPosition = scene.Camera.Position;
            const float texelSize = 160f / 2048f;
            scene.Camera.Position = new Vector3(originalPosition.X, originalPosition.Y, 256 * texelSize);
            Render(0.375f, true);
            var shadowMap = (RenderTarget2D)renderer.GetType().GetField("map", Private)!.GetValue(renderer)!;
            var beforeMove = new Color[shadowMap.Width * shadowMap.Height];
            shadowMap.GetData(beforeMove);
            scene.Camera.Position += new Vector3(0, 0, texelSize * 0.25f);
            Render(0.375f, true);
            var afterMove = new Color[beforeMove.Length];
            shadowMap.GetData(afterMove);
            if (!beforeMove.SequenceEqual(afterMove))
                throw new Exception("Shadow map shifted while moving less than a texel");
            scene.Camera.Position += new Vector3(0, 0, texelSize);
            Render(0.375f, true);
            shadowMap.GetData(afterMove);
            if (!beforeMove.SequenceEqual(afterMove))
                throw new Exception("Shadow map shifted while walking near its anchor");
            scene.Camera.Position += new Vector3(0, 0, 9);
            Render(0.375f, true);
            shadowMap.GetData(afterMove);
            if (beforeMove.SequenceEqual(afterMove))
                throw new Exception("Shadow map did not follow the camera after moving far away");

            Vector3 sunDirection = new(MathF.Sqrt(0.5f), MathF.Sqrt(0.5f), 0);
            scene.Camera.Position = sunDirection * (32 * texelSize);
            Render(0.375f, true);
            shadowMap.GetData(beforeMove);
            scene.Camera.Position += sunDirection * (texelSize * 0.2f);
            Render(0.375f, true);
            shadowMap.GetData(afterMove);
            if (!beforeMove.SequenceEqual(afterMove))
                throw new Exception("Shadow depth shifted while moving less than a texel along the sun direction");

            foreach (var (quality, expectedResolution) in new[]
            {
                (ShadowQualityLevel.Low, 1024),
                (ShadowQualityLevel.Medium, 1536),
                (ShadowQualityLevel.High, 2048)
            })
            {
                GameSettings.Current.ShadowQuality = quality;
                renderMap.Invoke(renderer, [chunks.Values, scene.Camera, 0.375f, time]);
                shadowMap = (RenderTarget2D)renderer.GetType().GetField("map", Private)!.GetValue(renderer)!;
                if (shadowMap.Width != expectedResolution || shadowMap.Height != expectedResolution)
                    throw new Exception($"Shadow quality {quality} used {shadowMap.Width}x{shadowMap.Height}");
            }
            GameSettings.Current.ShadowQuality = ShadowQualityLevel.None;
            renderMap.Invoke(renderer, [chunks.Values, scene.Camera, 0.375f, time]);
            if ((bool)renderer.GetType().GetProperty("Active")!.GetValue(renderer)!)
                throw new Exception("None shadow quality still rendered shadows");
            GameSettings.Current.ShadowQuality = ShadowQualityLevel.High;
            renderMap.Invoke(renderer, [chunks.Values, scene.Camera, 0.375f, time]);

            var effect = (Effect)renderer.GetType().GetField("effect", Private)!.GetValue(renderer)!;
            float overhead = 0.25f + MathF.Asin(0.99f) / MathHelper.TwoPi;
            Render(overhead - 0.0001f, true);
            var beforeOverhead = effect.Parameters["LightViewProjection"].GetValueMatrix();
            Render(overhead + 0.0001f, true);
            var afterOverhead = effect.Parameters["LightViewProjection"].GetValueMatrix();
            if (MathF.Abs(beforeOverhead.M11 - afterOverhead.M11) > 0.005f ||
                MathF.Abs(beforeOverhead.M12 - afterOverhead.M12) > 0.005f ||
                MathF.Abs(beforeOverhead.M21 - afterOverhead.M21) > 0.005f ||
                MathF.Abs(beforeOverhead.M22 - afterOverhead.M22) > 0.005f)
                throw new Exception("Shadow-map orientation flipped near noon");

            scene.Camera.Position = new Vector3(8, 10, 70);
            scene.Camera.Rotation = new Quaternion(-0.14f, 0, 0, 0);
            scene.Camera.FieldOfView = 0.23f;
            scene.ViewFrustum.Matrix = scene.Camera.View * scene.Camera.Projection;
            var farUnshadowed = Render(0.375f, false);
            var farShadowed = Render(0.375f, true);
            int farPixels = farUnshadowed.Zip(farShadowed).Count(pair =>
                pair.First != Color.Magenta && pair.Second.R + 12 < pair.First.R);
            if (farPixels < 10)
                throw new Exception($"Shadows were missing 62 blocks from the camera: {farPixels} pixels");
            scene.Camera.Position = originalPosition;
            scene.Camera.Rotation = new Quaternion(-0.55f, 0, 0, 0);
            scene.Camera.FieldOfView = 0.9f;
            scene.ViewFrustum.Matrix = scene.Camera.View * scene.Camera.Projection;

            var disabled = Render(0.375f, false);
            if (!baseline.SequenceEqual(disabled))
                throw new Exception("disabling sun shadows did not restore unshadowed rendering");

            var trackingCamera = new ModForge.Client.Camera
            {
                Position = scene.Camera.Position,
                Rotation = scene.Camera.Rotation,
                AspectRatio = 1,
                FieldOfView = scene.Camera.FieldOfView,
                FarPlane = scene.Camera.FarPlane
            };
            foreach (float sun in new[] { 0.3f, 0.375f, 0.5f, 0.625f, 0.7f })
            {
                scene.WorldTime.Process(new NetworkPacket(WorldTimeData.PacketCode,
                    new WorldTimeData { NormalizedTime = sun, DayLengthSeconds = 1440 }.Serialize()));
                Color[] Track(Vector3 position)
                {
                    trackingCamera.Position = position;
                    GameSettings.Current.SunShadows = true;
                    renderMap.Invoke(renderer, [chunks.Values, trackingCamera, sun, time]);
                    effect.Parameters["ViewProjection"].SetValue(scene.Camera.View * scene.Camera.Projection);
                    device.SetRenderTarget(target);
                    device.Clear(Color.Magenta);
                    device.BlendState = BlendState.Opaque;
                    device.DepthStencilState = DepthStencilState.Default;
                    device.RasterizerState = RasterizerState.CullCounterClockwise;
                    chunk.Draw(time);
                    var pixels = new Color[256 * 256];
                    target.GetData(pixels);
                    return pixels;
                }
                var first = Track(originalPosition);
                for (int step = 1; step <= 16; step++)
                {
                    var next = Track(originalPosition + new Vector3(step * 0.037f, 0, step * 0.027f));
                    int changed = first.Zip(next).Count(pair =>
                        Math.Abs(pair.First.R - pair.Second.R) > 12);
                    if (changed > first.Length / 50)
                        throw new Exception($"Shadow flickered while walking at {sun}, step {step}: {changed} pixels");
                }
            }
            scene.WorldTime.Process(new NetworkPacket(WorldTimeData.PacketCode,
                new WorldTimeData { NormalizedTime = 0.35, DayLengthSeconds = 1440 }.Serialize()));

            chunk.ApplyUpdate(new(8, 4, 8, "", 0));
            var clearBaseline = Render(0.375f, false);
            var clearMorning = Render(0.375f, true);
            foreach (float sun in new[] { 0.255f, 0.26f, 0.265f, 0.27f, 0.3f, 0.375f, 0.45f, 0.5f, 0.55f, 0.625f, 0.7f, 0.73f })
            {
                scene.WorldTime.Process(new NetworkPacket(WorldTimeData.PacketCode,
                    new WorldTimeData { NormalizedTime = sun, DayLengthSeconds = 1440 }.Serialize()));
                var unshadowed = Render(sun, false);
                var shadowed = Render(sun, true);
                int visible = unshadowed.Count(pixel => pixel != Color.Magenta);
                int selfShadow = unshadowed.Zip(shadowed).Count(pair =>
                    pair.First != Color.Magenta && pair.Second.R + 12 < pair.First.R);
                if (selfShadow > visible / 20)
                    throw new Exception($"Unoccluded floor self-shadowed at {sun}: {selfShadow}/{visible}");
            }
            scene.WorldTime.Process(new NetworkPacket(WorldTimeData.PacketCode,
                new WorldTimeData { NormalizedTime = 0.35, DayLengthSeconds = 1440 }.Serialize()));
            int castPixels = 0;
            for (int i = 0; i < baseline.Length; i++)
                if (baseline[i] == clearBaseline[i] && morning[i].R + 12 < clearMorning[i].R)
                    castPixels++;
            if (castPixels < 10)
                throw new Exception($"occluder did not cast a shadow on the floor: {castPixels}");
            chunk.ApplyUpdate(new(8, 4, 8, typeof(CutoutShadowBlock).FullName!, 20));
            var transparentCutout = Render(0.375f, true);
            if (!transparentCutout.SequenceEqual(clearMorning))
                throw new Exception("transparent cutout texels cast a shadow");
            CutoutShadowBlock.Alpha = 255;
            var opaqueCutout = Render(0.375f, true);
            var cutoutBaseline = Render(0.375f, false);
            int cutoutCast = 0;
            for (int i = 0; i < clearMorning.Length; i++)
                if (cutoutBaseline[i] == clearBaseline[i] && opaqueCutout[i].R + 12 < transparentCutout[i].R)
                    cutoutCast++;
            if (cutoutCast < 10) throw new Exception($"opaque cutout texels did not cast shadows: {cutoutCast}");
            chunks.Clear();
        }
    }
}

[ChunkBatched]
public sealed class ProbeLiquidSource(GameObject parent) : ProbeLiquid(parent)
{
    public override int FlowLevel => 0;
}

[ChunkBatched, HiddenBlockItem]
public sealed class ProbeLiquidFlow1(GameObject parent) : ProbeLiquid(parent)
{
    public override int FlowLevel => 1;
}

[ChunkBatched, HiddenBlockItem]
public sealed class ProbeLiquidFlow2(GameObject parent) : ProbeLiquid(parent)
{
    public override int FlowLevel => 2;
}

public abstract class ProbeLiquid(GameObject parent) : Block(parent), IChunkBatchedBlock, IFluidBlock
{
    private static Texture2D texture = null!;
    public override bool IsFluid => true;
    public override bool IsSolid => false;
    public override bool IsTransparent => true;
    public string FluidId => "probe:liquid";
    public abstract int FlowLevel { get; }
    public int MaxFlowLevel => 2;
    public Type FlowBlockType(int level) => level switch
    {
        1 => typeof(ProbeLiquidFlow1), 2 => typeof(ProbeLiquidFlow2),
        _ => throw new ArgumentOutOfRangeException(nameof(level))
    };
    public Texture2D GetChunkTexture() => texture ??= new Texture2D(GraphicsDevice, 1, 1);
}

[ChunkBatched]
public sealed class CutoutShadowBlock(GameObject parent) : Block(parent), IChunkBatchedBlock
{
    private static Texture2D? texture;
    public override bool IsTransparent => true;
    public override bool IsCutout => true;
    public static byte Alpha
    {
        set => texture!.SetData([new Color(255, 255, 255, (int)value)]);
    }
    public Texture2D GetChunkTexture()
    {
        if (texture == null)
        {
            texture = new Texture2D(GraphicsDevice, 1, 1);
            texture.SetData([Color.Transparent]);
        }
        return texture;
    }
}
