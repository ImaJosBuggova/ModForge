using System.Collections;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using BaseMod.Client;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client;
using ModForge.Client.Items;
using ModForge.Client.Scenes;
using ModForge.Client.World;
using ModForge.Client.Rendering;
using ModForge.Core.Network;
using ModForge.Core;

using var game = new ModForge.Client.ModForge();
var scene = new GameScene(game);
game.Scene = scene;
ModLoader.Mods.Add(typeof(WaterBlock).Assembly);
ModLoader.Mods.Add(typeof(CutoutShadowBlock).Assembly);
game.Components.Add(new WaterCheck(game, scene));
game.Run();

sealed class WaterCheck(ModForge.Client.ModForge game, GameScene scene) : GameComponent(game)
{
    public override void Update(GameTime time)
    {
        if (scene.Player?.Physics == null) return;
        ParticleProbe.Run(game, scene);
        if (Environment.GetCommandLineArgs().Contains("--particles-only"))
        {
            Console.WriteLine("particle probe passed");
            game.Exit();
            return;
        }
        SurfaceShadowProbe.Run(game, scene, time);
        var data = new ChunkData
        {
            Size = 16,
            TypeSet = [typeof(WaterBlock).FullName!, typeof(WaterFlow1Block).FullName!, typeof(StoneBlock).FullName!],
            Blocks = [new BlockData { X = 0, Y = 1, Z = 0, T = 0 },
                      new BlockData { X = 0, Y = 1, Z = 1, T = 1 },
                      new BlockData { X = 1, Y = 1, Z = 0, T = 2 }]
        };
        using var chunk = new Chunk(scene, data.Serialize());
        scene.Add(chunk);
        chunk.Update(time);
        var savedFrustum = scene.ViewFrustum.Matrix;
        using (var distantChunk = new Chunk(scene, new ChunkData
        {
            X = 100, Size = 16, TypeSet = [typeof(StoneBlock).FullName!],
            Blocks = [new BlockData { X = 0, Y = 1, Z = 0 }]
        }))
        {
            distantChunk.Update(time);
            distantChunk.ApplyUpdate(new(1601, 1, 0, typeof(StoneBlock).FullName!, 20));
            var distantMesh = typeof(Chunk).GetField("mesh", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(distantChunk)!;
            var dirtySections = (HashSet<(int, int, int)>)typeof(ChunkMesh)
                .GetField("dirtySections", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(distantMesh)!;
            var projection = Matrix.CreatePerspectiveFieldOfView(0.7f, 1f, 0.1f, 100f);
            scene.ViewFrustum.Matrix = Matrix.CreateLookAt(new Vector3(0, 5, 10), Vector3.Zero, Vector3.Up) * projection;
            distantChunk.Draw(time);
            if (dirtySections.Count == 0) throw new Exception("offscreen chunk rebuilt its mesh");
            scene.ViewFrustum.Matrix = Matrix.CreateLookAt(new Vector3(1600, 5, 10), new Vector3(1600, 0, 0), Vector3.Up) * projection;
            distantChunk.Draw(time);
            if (dirtySections.Count != 0) throw new Exception("visible chunk did not rebuild its mesh");
        }
        scene.ViewFrustum.Matrix = savedFrustum;
        var water = chunk.OfType<WaterBlock>().Single();
        if (water.IsSolid || !water.IsFluid || !water.IsTransparent || water.GetChunkTexture().IsDisposed ||
            water.GetChunkTexture().Width != water.GetChunkTexture().Height)
            throw new Exception("water block properties or texture");
        var flowing = chunk.OfType<WaterFlow1Block>().Single();
        foreach (var block in new WaterBlockBase[] { water, flowing })
        {
            var texture = block.GetChunkTexture();
            var first = new Color[texture.Width * texture.Height];
            var next = new Color[first.Length];
            texture.GetData(first);
            block.UpdateChunkTexture(texture, new GameTime(TimeSpan.FromSeconds(0.125), TimeSpan.Zero));
            texture.GetData(next);
            if (first.SequenceEqual(next)) throw new Exception("water texture did not animate");
        }
        if (ReferenceEquals(water.GetChunkTexture(), flowing.GetChunkTexture()))
            throw new Exception("flowing water did not use its own texture");
        var getHeldTexture = typeof(ItemRenderer).GetMethod("GetBlockTexture", BindingFlags.Instance | BindingFlags.NonPublic)!;
        GameSettings.Current.TextureQuality = TextureQualityLevel.Low;
        var heldLow = (Texture2D)getHeldTexture.Invoke(scene.ItemRenderer, [typeof(WaterBlock)])!;
        var stoneItem = BlockItems.Create().First(item => item.BlockType == typeof(StoneBlock));
        if (!BlockItems.Create().Any(item => item.BlockType == typeof(IronBlock) && item.Id == "base:iron"))
            throw new Exception("iron block item was not discovered");
        var lowIcon = scene.ItemRenderer.GetIcon(stoneItem);
        GameSettings.Current.TextureQuality = TextureQualityLevel.High;
        var heldHigh = (Texture2D)getHeldTexture.Invoke(scene.ItemRenderer, [typeof(WaterBlock)])!;
        if (heldHigh.Width != heldLow.Width * 4)
            throw new Exception("held block retained the low-quality texture after switching to high");
        if (!lowIcon.IsDisposed || ReferenceEquals(lowIcon, scene.ItemRenderer.GetIcon(stoneItem)))
            throw new Exception("block icon was not regenerated after changing texture quality");
        GameSettings.Current.TextureQuality = TextureQualityLevel.High;
        int highTextureSize = water.GetChunkTexture().Width;
        GameSettings.Current.TextureQuality = TextureQualityLevel.Medium;
        int mediumTextureSize = water.GetChunkTexture().Width;
        if (mediumTextureSize != Math.Max(1, highTextureSize / 2))
            throw new Exception($"medium water texture was not half resolution: {highTextureSize}->{mediumTextureSize}, setting {GameSettings.Current.TextureQuality}");
        GameSettings.Current.TextureQuality = TextureQualityLevel.Low;
        var lowTexture = water.GetChunkTexture();
        if (lowTexture.Width != Math.Max(1, highTextureSize / 4))
            throw new Exception("low water texture was not quarter resolution");
        var lowFrame = new Color[lowTexture.Width * lowTexture.Height];
        var nextLowFrame = new Color[lowFrame.Length];
        lowTexture.GetData(lowFrame);
        water.UpdateChunkTexture(lowTexture, new GameTime(TimeSpan.FromSeconds(0.125), TimeSpan.Zero));
        lowTexture.GetData(nextLowFrame);
        if (lowFrame.SequenceEqual(nextLowFrame)) throw new Exception("downscaled water atlas did not animate");
        GameSettings.Current.TextureQuality = TextureQualityLevel.High;
        var tint = water.ChunkTint;
        if (tint.B <= tint.R) throw new Exception("water should be blue-tinted");
        var tints = new HashSet<Color>();
        for (int x = -2048; x <= 2048; x += 512)
        for (int z = -2048; z <= 2048; z += 512)
        {
            water.Position = new Vector3(x, 1, z);
            var biomeAt = typeof(WaterBlock).Assembly.GetType("BaseMod.Shared.WorldBiome")!
                .GetMethod("At", BindingFlags.Public | BindingFlags.Static)!;
            string biome = biomeAt.Invoke(null, [x, z])!.ToString()!;
            var expected = biome switch
            {
                "Forest" => new Color(65, 139, 130),
                "Desert" => new Color(54, 152, 187),
                "Mountains" => new Color(64, 135, 192),
                _ => new Color(45, 114, 195)
            };
            if (water.ChunkTint != expected) throw new Exception($"wrong water tint for {biome}");
            tints.Add(water.ChunkTint);
        }
        water.Position = new Vector3(0, 1, 0);
        if (tints.Count < 3) throw new Exception("water tint did not vary across biomes");
        if (BlockItems.Create().Any(item => item.BlockType == typeof(WaterFlow1Block)) ||
            !BlockItems.Create().Any(item => item.BlockType == typeof(WaterBlock)))
            throw new Exception("water source or flow items");
        var mesh = typeof(Chunk).GetField("mesh", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(chunk)!;
        var batches = (IDictionary)typeof(ChunkMesh).GetField("batches", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(mesh)!;
        int transparent = 0, opaque = 0;
        foreach (IEnumerable section in batches.Values)
        foreach (var entry in section)
        {
            var batch = ((Texture2D texture, VertexBuffer buffer, int count, bool transparent))entry;
            if (batch.transparent) transparent += batch.count;
            else opaque += batch.count;
        }
        if (transparent != 54 || opaque != 36)
            throw new Exception($"water/solid face culling: transparent={transparent}, opaque={opaque}");
        scene.Player.Position = new Vector3(0, 0.6f, 3);
        scene.Player.Physics.MoveHorizontal(new Vector3(0, 0, -3));
        if (scene.Player.Position.Z > 0.01f) throw new Exception("water blocked player movement");
        float initialY = scene.Player.Position.Y;
        scene.Player.Physics.Update(0.1f);
        float descent = initialY - scene.Player.Position.Y;
        if (descent is <= 0 or >= 0.1f) throw new Exception($"water did not slow falling: {descent}");
        chunk.Draw(time);
        using var target = new RenderTarget2D(game.GraphicsDevice, 128, 128, false, SurfaceFormat.Color, DepthFormat.Depth24);
        var oldTargets = game.GraphicsDevice.GetRenderTargets();
        scene.Camera.Position = new Vector3(0, 1, 4);
        scene.Camera.Rotation = Quaternion.Identity;
        scene.Camera.AspectRatio = 1;
        scene.Camera.FieldOfView = 0.5f;
        scene.ViewFrustum.Matrix = scene.Camera.View * scene.Camera.Projection;
        Color[] Render(bool includeStone)
        {
            var sample = new ChunkData { Size = 16,
                TypeSet = [typeof(LeavesBlock).FullName!, typeof(StoneBlock).FullName!],
                Blocks = includeStone
                    ? [new BlockData { X = 0, Y = 1, Z = 1 }, new BlockData { X = 0, Y = 1, Z = 0, T = 1 }]
                    : [new BlockData { X = 0, Y = 1, Z = 1 }] };
            using var sampleChunk = new Chunk(scene, sample.Serialize());
            sampleChunk.Update(time);
            game.GraphicsDevice.SetRenderTarget(target);
            game.GraphicsDevice.Clear(Color.Magenta);
            game.GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            game.GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
            sampleChunk.Draw(time);
            var pixels = new Color[128 * 128];
            target.GetData(pixels);
            return pixels;
        }
        var leavesOnly = Render(false);
        var behindLeaves = Render(true);
        game.GraphicsDevice.SetRenderTargets(oldTargets);
        int visibleBehind = leavesOnly.Zip(behindLeaves).Count(pair =>
            pair.First == Color.Magenta && pair.Second != Color.Magenta);
        if (visibleBehind < 10) throw new Exception($"blocks not visible through leaf holes: {visibleBehind} pixels");

        var transparentDraw = typeof(Chunk).GetMethod("DrawTransparent", BindingFlags.Instance | BindingFlags.NonPublic)!;
        using (var waterSample = new Chunk(scene, new ChunkData { Size = 16,
            TypeSet = [typeof(WaterBlock).FullName!], Blocks = [new BlockData { X = 0, Y = 1, Z = 1 }] }.Serialize()))
        using (var stoneSample = new Chunk(scene, new ChunkData { Size = 16,
            TypeSet = [typeof(StoneBlock).FullName!], Blocks = [new BlockData { X = 0, Y = 1, Z = 0 }] }.Serialize()))
        {
            waterSample.Update(time);
            stoneSample.Update(time);
            Color[] RenderWater(Vector3 cameraPosition, bool water)
            {
                scene.Camera.Position = cameraPosition;
                scene.ViewFrustum.Matrix = scene.Camera.View * scene.Camera.Projection;
                game.GraphicsDevice.SetRenderTarget(target);
                game.GraphicsDevice.Clear(Color.Magenta);
                game.GraphicsDevice.DepthStencilState = DepthStencilState.Default;
                game.GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
                stoneSample.Draw(time);
                if (water) transparentDraw.Invoke(waterSample, [time]);
                var pixels = new Color[128 * 128];
                target.GetData(pixels);
                return pixels;
            }
            var opaqueOnly = RenderWater(new Vector3(0, 1, 4), false);
            var withWater = RenderWater(new Vector3(0, 1, 4), true);
            if (opaqueOnly[64 * 128 + 64] == withWater[64 * 128 + 64])
                throw new Exception("water was not rendered in front of opaque geometry");
            var insideOpaque = RenderWater(new Vector3(0, 1, 1), false);
            var insideWater = RenderWater(new Vector3(0, 1, 1), true);
            if (insideOpaque[64 * 128 + 64] == insideWater[64 * 128 + 64])
                throw new Exception("water surface disappeared from inside");
        }
        game.GraphicsDevice.SetRenderTargets(oldTargets);

        var rayData = new ChunkData { Size = 16,
            TypeSet = [typeof(WaterBlock).FullName!, typeof(StoneBlock).FullName!],
            Blocks = [new BlockData { X = 0, Y = 1, Z = 1 }, new BlockData { X = 0, Y = 1, Z = 0, T = 1 }] };
        using (var rayChunk = new Chunk(scene, rayData.Serialize()))
        {
            rayChunk.Update(time);
            if (!rayChunk.Octree.Raycast(new Ray(new Vector3(0, 1, 3), Vector3.Forward), 5, out var hit, out _) ||
                hit is not StoneBlock)
                throw new Exception("water blocked targeting the stone behind it");
            if (rayChunk.Octree.Raycast(new Ray(new Vector3(0, 1, 3), Vector3.Forward), 1.8f, out _, out _))
                throw new Exception("water was targetable within reach");
        }

        var empty = new Chunk(scene, new ChunkData { X = 5, Size = 16 }.Serialize());
        typeof(GameScene).GetMethod("AddLocal", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(scene, [empty]);
        empty.Update(time);
        if (game.Components.Contains(empty)) throw new Exception("Empty chunk was added as a component");
        empty.ApplyUpdate(new(80, 1, 0, typeof(WaterBlock).FullName!, 20));
        if (!game.Components.Contains(empty)) throw new Exception("New block in empty chunk cannot be drawn");
        var transparentChunks = (IEnumerable<Chunk>)typeof(GameScene)
            .GetProperty("TransparentChunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        var shadowChunks = (IEnumerable<Chunk>)typeof(GameScene)
            .GetProperty("ShadowChunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        if (!transparentChunks.Contains(empty)) throw new Exception("New water chunk was not tracked");
        if (shadowChunks.Contains(empty)) throw new Exception("Water-only chunk was tracked as a shadow caster");
        empty.ApplyUpdate(new(81, 1, 0, typeof(StoneBlock).FullName!, 20));
        if (!shadowChunks.Contains(empty)) throw new Exception("New opaque chunk was not tracked as a shadow caster");
        empty.ApplyUpdate(new(81, 1, 0, "", 0));
        if (shadowChunks.Contains(empty)) throw new Exception("Removed shadow caster was still tracked");
        empty.ApplyUpdate(new(80, 1, 0, "", 0));
        if (transparentChunks.Contains(empty)) throw new Exception("Empty water chunk was still tracked");
        scene.Remove(empty);

        var chunks = (Dictionary<(int, int, int), Chunk>)typeof(GameScene)
            .GetField("chunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        chunks.Add((0, 0, 0), chunk);
        var predictions = scene.BlockPredictions;
        var stoneKey = (1, 1, 0);
        int Health() => chunk.OfType<StoneBlock>().SingleOrDefault(b => b.Position == new Vector3(1, 1, 0))?.Health.Value ?? 0;
        var oldStone = chunk.OfType<StoneBlock>().Single();
        chunk.ApplyUpdate(new(1, 1, 0, "ModForge.Client.Mods.Base.StoneBlock", 19));
        if (!ReferenceEquals(oldStone, chunk.OfType<StoneBlock>().Single()) || Health() != 19)
            throw new Exception("Legacy block health update unnecessarily replaced the block");
        chunk.ApplyUpdate(new(1, 1, 0, typeof(StoneBlock).FullName!, 20));
        void Ack(int id, BlockInteractionUpdate? update = null)
        {
            byte[] encoded = update == null ? [] : BlockInteractionProtocol.WriteUpdate(update);
            byte[] data = new byte[4 + encoded.Length];
            BinaryPrimitives.WriteInt32LittleEndian(data, id);
            encoded.CopyTo(data, 4);
            predictions.Process(new NetworkPacket(BlockInteractionProtocol.PredictionResultCode, data));
        }
        predictions.Predict(1, stoneKey, true, null, 4);
        if (Health() != 16) throw new Exception("Mining was not predicted immediately");
        predictions.Predict(2, stoneKey, true, null, 4);
        Ack(1, new(1, 1, 0, typeof(StoneBlock).FullName!, 16));
        if (Health() != 12) throw new Exception("Pending mining did not survive earlier confirmation");
        Ack(2);
        if (Health() != 16) throw new Exception("Rejected mining was not rolled back");
        chunk.ApplyUpdate(new(1, 1, 0, typeof(StoneBlock).FullName!, 4));
        predictions.Predict(3, stoneKey, true, null, 4);
        if (Health() != 0) throw new Exception("Final mining hit was not predicted immediately");
        Ack(3);
        if (Health() != 4) throw new Exception("Rejected block destruction was not restored");
        var placeKey = (2, 1, 0);
        predictions.Predict(4, placeKey, false, typeof(StoneBlock).FullName!, 1);
        bool Placed() => chunk.OfType<StoneBlock>().Any(b => b.Position == new Vector3(2, 1, 0));
        if (!Placed()) throw new Exception("Placement was not predicted immediately");
        Ack(4);
        if (Placed()) throw new Exception("Rejected placement was not rolled back");
        predictions.Predict(5, placeKey, false, typeof(StoneBlock).FullName!, 1);
        Ack(5, new(2, 1, 0, typeof(StoneBlock).FullName!, 7));
        if (chunk.OfType<StoneBlock>().Single(b => b.Position == new Vector3(2, 1, 0)).Health.Value != 7)
            throw new Exception("Placement did not reconcile authoritative health");
        predictions.Predict(6, stoneKey, true, null, 1);
        predictions.Update(6);
        if (Health() != 4) throw new Exception("Timed-out prediction was not restored");
        predictions.Predict(7, (0, 1, 0), false, typeof(StoneBlock).FullName!, 1);
        if (!chunk.OfType<StoneBlock>().Any(b => b.Position == new Vector3(0, 1, 0)))
            throw new Exception("Placement into water was not predicted");
        Ack(7);
        if (!chunk.OfType<WaterBlock>().Any(b => b.Position == new Vector3(0, 1, 0)))
            throw new Exception("Rejected placement did not restore water");
        chunk.ApplyUpdate(new(1, 1, 0, typeof(StoneBlock).FullName!, 2));
        predictions.Predict(8, stoneKey, true, null, 1);
        Ack(8, new(1, 1, 0, typeof(StoneBlock).FullName!, 1));
        if (Health() != 1) throw new Exception("Confirmed hit incorrectly reapplied pending damage");
        Ack(9, new(1, 1, 0, typeof(StoneBlock).FullName!, 4));
        if (Health() != 4) throw new Exception("Confirmation without a local prediction was ignored");
        predictions.Predict(10, stoneKey, true, null, 4);
        var reveal = new BlockInteractionUpdate(1, 1, 1, typeof(StoneBlock).FullName!, 20);
        var result = BlockInteractionProtocol.WritePredictionResult(10, [new(1, 1, 0, "", 0), reveal]);
        predictions.Process(new NetworkPacket(BlockInteractionProtocol.PredictionResultCode, result[..^1]));
        if (chunk.OfType<StoneBlock>().Any(b => b.Position == new Vector3(1, 1, 1)))
            throw new Exception("Malformed prediction result partially applied");
        predictions.Process(new NetworkPacket(BlockInteractionProtocol.PredictionResultCode, result));
        if (Health() != 0 || !chunk.OfType<StoneBlock>().Any(b => b.Position == new Vector3(1, 1, 1)))
            throw new Exception("Prediction confirmation did not apply revealed block");
        chunk.ApplyUpdate(new(1, 1, 1, "", 0));
        chunk.ApplyUpdate(new(1, 1, 0, typeof(StoneBlock).FullName!, 4));
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            Client.Connect("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "PredictionProbe");
            using var peer = listener.AcceptTcpClient();
            peer.GetStream().ReadTimeout = 2000;
            peer.GetStream().HandlePacket();
            scene.Inventory.Process(new NetworkPacket(InventoryProtocol.StateCode,
                InventoryProtocol.Serialize(new InventoryState(1, false, new InventorySlot?[InventoryProtocol.SlotCount]))));
            typeof(GameScene).GetProperty("HasInitialState")!.SetValue(scene, true);
            typeof(ModForge.Client.Entities.Player).GetProperty("SelectedBlock")!.SetValue(scene.Player,
                chunk.OfType<StoneBlock>().Single(b => b.Position == new Vector3(1, 1, 0)));
            scene.Camera.Position = new Vector3(1, 1, 4);
            scene.Camera.Rotation = Quaternion.Identity;
            if (!BlockInteractionController.HandleInput(scene, true, false, false) || Health() != 3)
                throw new Exception("Click did not predict block damage immediately");
            if (!BlockInteractionController.HandleInput(scene, true, false, false) || Health() != 3)
                throw new Exception("Rapid extra click predicted a hit inside the server cooldown");
            var transformPacket = peer.GetStream().HandlePacket();
            var requestPacket = peer.GetStream().HandlePacket();
            if (transformPacket?.Code != 2 || requestPacket?.Code != BlockInteractionProtocol.PredictedRequestCode)
                throw new Exception("Click did not send the predicted block request");
            int requestId = BinaryPrimitives.ReadInt32LittleEndian(requestPacket.Data.AsSpan(BlockInteractionProtocol.RequestSize));
            Ack(requestId);
            if (Health() != 4) throw new Exception("Rejected click did not restore block health");
            var hand = typeof(GameScene).GetField("hand", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
            var swing = hand.GetType().GetField("swingRemaining", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var combat = typeof(GameScene).GetMethod("HandleCombatInput", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var slots = new InventorySlot?[InventoryProtocol.SlotCount];
            slots[0] = new InventorySlot(CombatProtocol.Bow, 1);
            slots[1] = new InventorySlot(CombatProtocol.Arrow, 1);
            scene.Inventory.Process(new NetworkPacket(InventoryProtocol.StateCode,
                InventoryProtocol.Serialize(new InventoryState(1, false, slots))));
            swing.SetValue(hand, 0f);
            combat.Invoke(scene, [true, false]);
            if ((float)swing.GetValue(hand)! != 0f)
                throw new Exception("Shooting the bow triggered the melee swing");
            bool shot = false;
            for (int i = 0; i < 3 && !shot; i++)
                shot = peer.GetStream().HandlePacket()?.Code == CombatProtocol.PredictedShotCode;
            if (!shot) throw new Exception("Bow did not send the predicted shot");
            slots[1] = null;
            scene.Inventory.Process(new NetworkPacket(InventoryProtocol.StateCode,
                InventoryProtocol.Serialize(new InventoryState(1, false, slots))));
            combat.Invoke(scene, [true, false]);
            if ((float)swing.GetValue(hand)! != 0f)
                throw new Exception("Bow without arrows triggered the melee swing");
            slots[0] = new InventorySlot(CombatProtocol.Sword, 1);
            scene.Inventory.Process(new NetworkPacket(InventoryProtocol.StateCode,
                InventoryProtocol.Serialize(new InventoryState(1, false, slots))));
            combat.Invoke(scene, [true, false]);
            if ((float)swing.GetValue(hand)! <= 0f)
                throw new Exception("Melee attack no longer triggered a swing");
            Client.Disconnect();
        }
        scene.Camera.Position = new Vector3(1, 1, 4);
        scene.ViewFrustum.Matrix = scene.Camera.View * scene.Camera.Projection;
        game.GraphicsDevice.SetRenderTarget(target);
        chunk.Draw(time);
        var samples = new List<double>();
        for (int i = 0; i < 8; i++)
        {
            var watch = Stopwatch.StartNew();
            predictions.Predict(20 + i, stoneKey, true, null, 4);
            chunk.Draw(time);
            watch.Stop();
            samples.Add(watch.Elapsed.TotalMilliseconds);
            Ack(20 + i);
            chunk.Draw(time);
        }
        double median = samples.Skip(2).Order().ElementAt(3);
        if (median >= 75) throw new Exception($"Predicted block render exceeded 75ms: {median:F1}ms");
        Console.WriteLine($"Predicted block update and draw median: {median:F2}ms");
        game.GraphicsDevice.SetRenderTargets(oldTargets);
        chunks.Remove((0, 0, 0));
        var notify = typeof(GameScene).GetMethod("ChunkContentsChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var flush = typeof(ChunkMesh).GetMethod("FlushChanges", BindingFlags.Instance | BindingFlags.NonPublic)!;
        int Vertices(Chunk value)
        {
            var valueMesh = typeof(Chunk).GetField("mesh", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(value);
            if (valueMesh == null) return 0;
            flush.Invoke(valueMesh, null);
            var sections = (IDictionary)typeof(ChunkMesh).GetField("batches", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(valueMesh)!;
            int result = 0;
            foreach (IEnumerable section in sections.Values)
            foreach (var entry in section)
                result += ((Texture2D texture, VertexBuffer buffer, int count, bool transparent))entry is var batch ? batch.count : 0;
            return result;
        }
        foreach (var (axis, dx, dy, dz) in new[] { ("X", 1, 0, 0), ("Y", 0, 1, 0), ("Z", 0, 0, 1) })
        {
            var origin = (-4, -4, -4);
            var next = (origin.Item1 + dx, origin.Item2 + dy, origin.Item3 + dz);
            byte ax = (byte)(dx == 1 ? 15 : 8), ay = (byte)(dy == 1 ? 15 : 8), az = (byte)(dz == 1 ? 15 : 8);
            byte bx = (byte)(dx == 1 ? 0 : 8), by = (byte)(dy == 1 ? 0 : 8), bz = (byte)(dz == 1 ? 0 : 8);
            Chunk Create((int x, int y, int z) key, byte x, byte y, byte z, string type)
            {
                var data = new ChunkData { X = key.x, Y = key.y, Z = key.z, Size = 16,
                    TypeSet = [type], Blocks = [new BlockData { X = x, Y = y, Z = z }] };
                return new Chunk(scene, data.Serialize());
            }
            using var left = Create(origin, ax, ay, az, typeof(WaterBlock).FullName!);
            using var right = Create(next, bx, by, bz, typeof(WaterFlow1Block).FullName!);
            chunks.Add(origin, left);
            left.Update(time);
            if (Vertices(left) != 36) throw new Exception($"{axis} initial boundary face");
            chunks.Add(next, right);
            right.Update(time);
            int leftConnected = 30;
            if (Vertices(left) != leftConnected || Vertices(right) != 30)
                throw new Exception($"{axis} water seam after neighbor load");
            var worldPosition = (next.Item1 * 16 + bx, next.Item2 * 16 + by, next.Item3 * 16 + bz);
            right.ApplyUpdate(new(worldPosition.Item1, worldPosition.Item2, worldPosition.Item3, "", 0));
            if (Vertices(left) != 36) throw new Exception($"{axis} missing face after removal");
            right.ApplyUpdate(new(worldPosition.Item1, worldPosition.Item2, worldPosition.Item3, typeof(WaterFlow1Block).FullName!, 20));
            if (Vertices(left) != leftConnected) throw new Exception($"{axis} seam after replacement");
            notify.Invoke(scene, [right]);
            chunks.Remove(next);
            if (Vertices(left) != 36) throw new Exception($"{axis} missing face after unload");
            chunks.Remove(origin);
        }

        using var sky = new SkyRenderer(game.GraphicsDevice);
        var drawStars = typeof(SkyRenderer).GetMethod("DrawStars", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var stars = (VertexPositionColor[])typeof(SkyRenderer).GetField("_starVertices", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(sky)!;
        drawStars.Invoke(sky, [0f, 0f]);
        var firstStar = stars[0].Position;
        if (firstStar == Vector3.Zero) throw new Exception("night stars were not created");
        drawStars.Invoke(sky, [0.2f, 0f]);
        if (stars[0].Position == firstStar) throw new Exception("stars did not rotate with world time");
        var beforeDay = stars[0];
        drawStars.Invoke(sky, [0.4f, 1f]);
        if (stars[0].Position != beforeDay.Position) throw new Exception("stars were drawn during daytime");
        Console.WriteLine("water client probe passed");
        game.Exit();
    }
}
