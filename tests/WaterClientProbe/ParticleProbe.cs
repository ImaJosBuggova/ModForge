using System.Reflection;
using BaseMod.Client;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Rendering;
using ModForge.Client.Scenes;
using ModForge.Client.World;
using ModForge.Core.Network;

static class ParticleProbe
{
    public static void Run(ModForge.Client.ModForge game, GameScene scene)
    {
        var particles = scene.Particles;
        var cameraPosition = scene.Camera.Position;
        var cameraRotation = scene.Camera.Rotation;
        var targets = game.GraphicsDevice.GetRenderTargets();
        using var target = new RenderTarget2D(game.GraphicsDevice, 128, 128, false, SurfaceFormat.Color, DepthFormat.Depth24);
        try
        {
            scene.Camera.Position = new Vector3(320, 2, 324);
            scene.Camera.Rotation = Quaternion.Identity;
            var particle = new Particle(new Vector3(320, 2, 321), Vector3.Zero, Vector3.Zero,
                1f, 0.6f, 0.6f, Color.Red, Color.Red);
            if (!particles.Spawn(particle)) throw new Exception("Particle was not spawned");
            game.GraphicsDevice.SetRenderTarget(target);
            game.GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Black, 1, 0);
            particles.Draw(new GameTime());
            var pixels = new Color[128 * 128];
            target.GetData(pixels);
            if (!pixels.Any(pixel => pixel.R > 100 && pixel.G < 20))
                throw new Exception("Shader did not render billboard particles");
            particles.Update(new GameTime(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2)));
            if (particles.ParticleCount != 0) throw new Exception("Particle did not expire");
            using (var texture = new Texture2D(game.GraphicsDevice, 2, 1))
            {
                texture.SetData([Color.Blue, Color.Lime]);
                particles.Spawn(particle with { StartColor = Color.White, EndColor = Color.White,
                    Texture = texture, Source = new Rectangle(1, 0, 1, 1) });
                game.GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Black, 1, 0);
                particles.Draw(new GameTime());
                target.GetData(pixels);
                if (!pixels.Any(pixel => pixel.G > 100 && pixel.B < 20))
                    throw new Exception("Particle did not render the requested texture region");
                particles.Update(new GameTime(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2)));
            }

            var chunks = (Dictionary<(int, int, int), Chunk>)typeof(GameScene)
                .GetField("chunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
            var chunk = new Chunk(scene, new ChunkData
            {
                X = 20, Z = 20, Size = 16,
                TypeSet = [typeof(TorchWestBlock).FullName!, typeof(StoneBlock).FullName!],
                Blocks = [new BlockData { X = 0, Y = 1, Z = 1, T = 0 },
                    new BlockData { X = 1, Y = 1, Z = 1, T = 1 }]
            });
            chunks.Add((20, 0, 20), chunk);
            scene.Add(chunk);
            chunk.Update(new GameTime());
            typeof(Chunk).GetMethod("SetRanges", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(chunk, [true, true]);
            var torch = chunk.OfType<TorchWestBlock>().Single();
            if (torch.ParticlePosition.X <= torch.Position.X)
                throw new Exception("Wall torch emitter offset was ignored");
            Type?[] expected = [typeof(TorchWestBlock), typeof(TorchEastBlock), null, typeof(TorchBlock),
                typeof(TorchNorthBlock), typeof(TorchSouthBlock)];
            for (byte face = 0; face < expected.Length; face++)
                if (torch.PredictPlacementType(face) != expected[face])
                    throw new Exception($"Incorrect predicted torch orientation for face {face}");
            chunk.ApplyUpdate(new(320, 1, 321, typeof(TorchWestBlock).FullName!, 20, false));
            chunk.ApplyUpdate(new(321, 1, 321, typeof(StoneBlock).FullName!, 20, false));
            particles.Update(new GameTime(TimeSpan.FromSeconds(0.25), TimeSpan.FromSeconds(0.25)));
            if (particles.ParticleCount != 0) throw new Exception("Depth-only chunk emitted particles");
            chunk.ApplyUpdate(new(320, 1, 321, typeof(TorchWestBlock).FullName!, 20));
            particles.Update(new GameTime(TimeSpan.FromSeconds(0.25), TimeSpan.FromSeconds(0.25)));
            if (particles.ParticleCount == 0) throw new Exception("Torch did not emit flame particles");

            int before = particles.ParticleCount;
            var predictions = scene.BlockPredictions;
            predictions.Predict(899, (322, 1, 321), false, typeof(TorchEastBlock).FullName!, 1, 1);
            var predictedTorch = chunk.OfType<TorchEastBlock>().Single();
            if (predictedTorch.Health.Value != 1 || predictedTorch.MaxHealth != 1)
                throw new Exception("Predicted torch health is incorrect");
            predictions.Process(new NetworkPacket(BlockInteractionProtocol.PredictionResultCode,
                BlockInteractionProtocol.WritePredictionResult(899, [new(322, 1, 321, "", 0)])));
            if (chunk.OfType<TorchEastBlock>().Any()) throw new Exception("Rejected torch was not rolled back");
            predictions.Predict(900, (321, 1, 321), true, null, 20);
            int after = particles.ParticleCount;
            if (after != before + 24) throw new Exception("Predicted block break did not emit textured debris");
            predictions.Process(new NetworkPacket(BlockInteractionProtocol.PredictionResultCode,
                BlockInteractionProtocol.WritePredictionResult(900, [new(321, 1, 321, "", 0)])));
            if (particles.ParticleCount != after) throw new Exception("Block confirmation duplicated debris");
            chunk.ApplyUpdate(new(321, 1, 321, typeof(StoneBlock).FullName!, 20));
            predictions.ApplyServer(new(321, 1, 321, "", 0));
            if (particles.ParticleCount != after + 24) throw new Exception("Remote block break did not emit debris");
            chunk.ApplyUpdate(new(320, 1, 321, "", 0));
            particles.Update(new GameTime(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2)));
            if (particles.ParticleCount != 0) throw new Exception("Removed torch continued emitting particles");
            scene.Remove(chunk);
            chunks.Remove((20, 0, 20));

            for (int i = 0; i < ParticleSystem.Capacity; i++)
                if (!particles.Spawn(particle)) throw new Exception("Particle capacity not reached");
            if (particles.Spawn(particle)) throw new Exception("Particle capacity exceeded");
            particles.Draw(new GameTime());
            particles.Update(new GameTime(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2)));
            if (particles.ParticleCount != 0) throw new Exception("Large batch did not expire");
        }
        finally
        {
            game.GraphicsDevice.SetRenderTargets(targets);
            scene.Camera.Position = cameraPosition;
            scene.Camera.Rotation = cameraRotation;
        }
    }
}
