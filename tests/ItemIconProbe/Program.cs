using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Rendering;
using ModForge.Client.Scenes;
using ModForge.Client;
using ModForge.Client.Blocks;
using ModForge.Client.Items;
using System.Reflection;
using ModForge.Core.Network;

using var game = new ModForge.Client.ModForge();
game.Components.Add(new IconCheck(game));
game.Run();

sealed class IconCheck(ModForge.Client.ModForge game) : GameComponent(game)
{
    public override void Update(GameTime time)
    {
        var scene = new GameScene(game);
        CheckShadowAnchor();
        using var renderer = new ItemRenderer(scene);
        using var target = new RenderTarget2D(game.GraphicsDevice, 32, 32);
        CheckBlockModels(scene, renderer);
        CheckWorldItemLighting();
        var axe = new BaseMod.Client.Axe();
        if (!axe.Model.Any(part => part.Offset.Z < -0.15f) ||
            axe.Model.Any(part => Math.Abs(part.Offset.X) > 0.1f))
            throw new Exception("Axe blade is not aligned with the forward swing");
        var bow = new BaseMod.Client.Bow();
        var heldPose = typeof(FirstPersonHand).GetMethod("HeldPose", BindingFlags.Static | BindingFlags.NonPublic)!;
        var emptyPose = (Matrix)heldPose.Invoke(null, [16f / 9f, 0f, false])!;
        var itemPose = (Matrix)heldPose.Invoke(null, [16f / 9f, 0f, true])!;
        if (itemPose.Translation.Y > emptyPose.Translation.Y - 0.19f)
            throw new Exception("Held items were not lowered");
        foreach (var item in new ModForge.Client.Items.Item[] { new BaseMod.Client.Sword(), bow })
        {
            var forward = Vector3.TransformNormal(Vector3.Right, item.HeldRotation);
            if (forward.Z > -0.99f || Math.Abs(forward.X) > 0.01f)
                throw new Exception($"{item.Name} is not oriented forward when held");
        }
        if (bow.Model[1].RotationZ <= 0 || bow.Model[3].RotationZ >= 0 ||
            bow.Model[2].Offset.X >= bow.Model[1].Offset.X ||
            bow.Model[4].Offset.X >= bow.Model[3].Offset.X)
            throw new Exception("Bow limbs do not curve toward the string");
        game.GraphicsDevice.SetRenderTarget(target);
        foreach (var item in new ModForge.Client.Items.Item[]
                 { new BaseMod.Client.Shovel(), new BaseMod.Client.Sword(), new BaseMod.Client.Axe(),
                   new BaseMod.Client.Pickaxe(), new BaseMod.Client.Seeds(), bow, new BaseMod.Client.Arrow() })
        {
            var icon = renderer.GetIcon(item) ?? throw new Exception($"Missing {item.Id} icon");
            if (!ReferenceEquals(icon, renderer.GetIcon(item))) throw new Exception("Icon was not cached");
            var pixels = new Color[icon.Width * icon.Height];
            icon.GetData(pixels);
            if (pixels.Count(pixel => pixel.A > 0) < 100 || pixels.All(pixel => pixel.A > 0))
                throw new Exception($"Missing or opaque {item.Id} model");
            if (!game.GraphicsDevice.GetRenderTargets().Any(binding => binding.RenderTarget == target))
                throw new Exception("Render target was not restored");
            if (item is not (BaseMod.Client.Bow or BaseMod.Client.Arrow or BaseMod.Client.Seeds) && item.MaxDurability <= 0)
                throw new Exception("Missing client durability");
            if (item is BaseMod.Client.Arrow && item.Model.Count < 4)
                throw new Exception("Arrow is missing its shaft, tip, or fletching");
        }
        game.GraphicsDevice.SetRenderTarget(null);
        Console.WriteLine("Item icon probe passed");
        game.Exit();
    }

    private void CheckWorldItemLighting()
    {
        var scene = new GameScene(game);
        scene.Camera.Position = new Vector3(0, 0, 3);
        scene.WorldTime.Process(new NetworkPacket(WorldTimeData.PacketCode,
            new WorldTimeData { NormalizedTime = 0.75, DayLengthSeconds = 1200 }.Serialize()));
        var lightingType = typeof(ItemRenderer).Assembly.GetType("ModForge.Client.World.ClientLighting")!;
        var lighting = Activator.CreateInstance(lightingType, scene)!;
        typeof(GameScene).GetField("lighting", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(scene, lighting);
        var shadowType = typeof(ItemRenderer).Assembly.GetType("ModForge.Client.Rendering.SunShadowRenderer")!;
        using var shadows = (IDisposable)Activator.CreateInstance(shadowType, game.GraphicsDevice)!;
        typeof(GameScene).GetField("<SunShadows>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(scene, shadows);
        shadowType.GetMethod("Render")!.Invoke(shadows,
            [Array.Empty<ModForge.Client.World.Chunk>(), scene.Camera, 0.75f, new GameTime()]);
        var shader = (Effect)shadowType.GetField("effect", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(shadows)!;
        using var renderer = new ItemRenderer(scene);
        using var torch = new BaseMod.Client.TorchBlock(scene) { Position = new Vector3(0, 0, 1.5f) };
        using var target = new RenderTarget2D(game.GraphicsDevice, 128, 128, false, SurfaceFormat.Color, DepthFormat.Depth24);
        using var surface = new LitProbeBlock(scene);
        using var normal = new Texture2D(game.GraphicsDevice, 1, 1);
        using var specular = new Texture2D(game.GraphicsDevice, 1, 1);
        normal.SetData([new Color(128, 128, 255)]);
        specular.SetData([new Color(80, 255, 128)]);
        NormalMaps.Register(surface.GetChunkTexture(), normal);
        SpecularMaps.Register(surface.GetChunkTexture(), specular);
        var device = game.GraphicsDevice;
        var previous = device.GetRenderTargets();
        var previousDepth = device.DepthStencilState;
        var previousBlend = device.BlendState;
        var previousRasterizer = device.RasterizerState;
        var add = lightingType.GetMethod("Add")!;
        var remove = lightingType.GetMethod("Remove")!;
        var block = new ProbeBlockItem(typeof(LitProbeBlock), "test:lit");
        var modelItem = new LitModelItem(surface.GetChunkTexture());
        var projection = Matrix.CreateOrthographic(1, 1, 0.1f, 20f);
        Color Render(Item item, bool held)
        {
            device.SetRenderTarget(null);
            device.SetRenderTarget(target);
            device.DepthStencilState = DepthStencilState.Default;
            device.BlendState = BlendState.Opaque;
            device.RasterizerState = RasterizerState.CullNone;
            device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Transparent, 1, 0);
            if (held)
                renderer.DrawHeld(item, Matrix.CreateTranslation(0, -0.25f, -3), 1f,
                    Matrix.Identity, projection, Color.White, firstPerson: true);
            else
                renderer.DrawDropped(item, Matrix.Identity, scene.Camera.View, projection);
            var pixels = new Color[128 * 128];
            target.GetData(pixels);
            return pixels[64 * 128 + 64];
        }
        try
        {
            foreach (var item in new Item[] { block, modelItem })
            foreach (bool held in new[] { false, true })
            {
                var dark = Render(item, held);
                add.Invoke(lighting, [torch]);
                var lit = Render(item, held);
                if (lit.R < dark.R + 15 || lit.R <= lit.B)
                    throw new Exception($"Local light did not illuminate {(held ? "held" : "dropped")} {item.Id}: {dark} -> {lit}");
                if (shader.Parameters["UseNormalMap"].GetValueSingle() != 1f ||
                    shader.Parameters["UseSpecularMap"].GetValueSingle() != 1f)
                    throw new Exception("Held/dropped item did not bind terrain normal and specular maps");
                remove.Invoke(lighting, [torch]);
                var restored = Render(item, held);
                if (restored != dark)
                    throw new Exception($"Removing the torch did not restore {item.Id} lighting");
            }
            add.Invoke(lighting, [torch]);
            foreach (var item in new Item[] { block, modelItem })
            foreach (bool held in new[] { false, true })
            {
                normal.SetData([new Color(128, 128, 255)]);
                specular.SetData([new Color(80, 255, 128)]);
                var flatMetal = Render(item, held);
                normal.SetData([new Color(218, 128, 218)]);
                var tiltedMetal = Render(item, held);
                normal.SetData([new Color(128, 128, 255)]);
                specular.SetData([new Color(255, 0, 0)]);
                var rough = Render(item, held);
                if (Math.Abs(flatMetal.R - tiltedMetal.R) < 3 || Math.Abs(flatMetal.R - rough.R) < 3)
                    throw new Exception($"Material maps did not affect {(held ? "held" : "dropped")} {item.Id}: " +
                        $"flat={flatMetal}, tilted={tiltedMetal}, rough={rough}");
            }
            remove.Invoke(lighting, [torch]);
            surface.GetChunkTexture().SetData([Color.Transparent]);
            if (Render(modelItem, false).A != 0 || Render(modelItem, true).A != 0)
                throw new Exception("Transparent item texture was rendered as an opaque model");
            var icon = renderer.GetIcon(modelItem);
            var iconPixels = new Color[icon.Width * icon.Height];
            icon.GetData(iconPixels);
            if (iconPixels.Any(pixel => pixel.A > 0))
                throw new Exception("Transparent item texture was rendered opaque in its icon");
            var shadowField = typeof(GameScene).GetField("<SunShadows>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!;
            shadowField.SetValue(scene, null);
            try
            {
                if (Render(modelItem, false).A != 0 || Render(modelItem, true).A != 0)
                    throw new Exception("Transparent item texture was rendered opaque in the fallback renderer");
                surface.GetChunkTexture().SetData([Color.White]);
                if (Render(modelItem, false).A == 0 || Render(modelItem, true).A == 0)
                    throw new Exception("Opaque item texture was invisible in the fallback renderer");
            }
            finally
            {
                shadowField.SetValue(scene, shadows);
            }
        }
        finally
        {
            device.SetRenderTargets(previous);
            device.DepthStencilState = previousDepth;
            device.BlendState = previousBlend;
            device.RasterizerState = previousRasterizer;
            LitProbeBlock.DisposeTexture();
        }
    }

    private void CheckBlockModels(GameScene scene, ItemRenderer renderer)
    {
        var device = game.GraphicsDevice;
        using var target = new RenderTarget2D(device, 128, 128, false, SurfaceFormat.Color, DepthFormat.Depth24);
        var previous = device.GetRenderTargets();
        var rasterizer = device.RasterizerState;
        var depth = device.DepthStencilState;
        var blend = device.BlendState;
        try
        {
            device.SetRenderTarget(target);
            device.RasterizerState = RasterizerState.CullNone;
            device.DepthStencilState = DepthStencilState.Default;
            device.BlendState = BlendState.Opaque;
            var projection = Matrix.CreateOrthographic(1, 1, 0.1f, 20f);
            var frontView = Matrix.CreateLookAt(new Vector3(0, 0, 3), Vector3.Zero, Vector3.Up);
            var topView = Matrix.CreateLookAt(new Vector3(0, 3, 0), Vector3.Zero, Vector3.Backward);
            var cube = new ProbeBlockItem(typeof(FaceTextureBlock), "test:faces");
            Color[] Render(bool held, Matrix view, Item item)
            {
                device.SetRenderTarget(null);
                device.SetRenderTarget(target);
                device.DepthStencilState = DepthStencilState.Default;
                device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Transparent, 1, 0);
                if (held) renderer.DrawHeld(item, Matrix.CreateTranslation(0, -0.25f, 0), 1f, view, projection, Color.White);
                else renderer.DrawDropped(item, Matrix.Identity, view, projection);
                var pixels = new Color[128 * 128];
                target.GetData(pixels);
                return pixels;
            }
            foreach (bool held in new[] { false, true })
            {
                var front = Render(held, frontView, cube);
                var top = Render(held, topView, cube);
                if (!front.Any(p => p.R > 20 && p.G < 10) || !top.Any(p => p.G > 20 && p.R < 10))
                    throw new Exception($"Block faces use the wrong terrain textures (held={held})");
                var custom = Render(held, frontView, new ProbeBlockItem(typeof(CutoutModelBlock), "test:cutout"));
                if (!custom.Any(p => p.B > 20) || custom.Count(p => p.A > 0) > (held ? 3000 : 600))
                    throw new Exception($"Custom cutout block was rendered as a cube (held={held})");
                var plant = Render(held, frontView, new ProbeBlockItem(typeof(CutoutPlantBlock), "test:plant"));
                if (!plant.Any(p => p.B > 20) || plant.Count(p => p.A > 0) > (held ? 3000 : 600))
                    throw new Exception($"Plant cutout was not rendered correctly (held={held}, visible={plant.Count(p => p.A > 0)}, blue={plant.Max(p => p.B)})");
                var torch = Render(held, frontView, new ProbeBlockItem(typeof(BaseMod.Client.TorchBlock), "test:torch"));
                if (!torch.Any(p => p.A > 0) || torch.Count(p => p.A > 0) >= front.Count(p => p.A > 0) / 2)
                    throw new Exception($"Torch did not use its terrain model (held={held})");
            }
            device.SetRenderTarget(null);
            device.SetRenderTarget(target);
            device.DepthStencilState = DepthStencilState.Default;
            device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Transparent, 1, 0);
            var wideProjection = Matrix.CreateOrthographic(1.4f, 1.4f, 0.1f, 20f);
            renderer.DrawDropped(cube, Matrix.CreateTranslation(-0.45f, 0, 0), frontView, wideProjection);
            renderer.DrawDropped(new ProbeBlockItem(typeof(CutoutModelBlock), "test:cutout"),
                Matrix.Identity, frontView, wideProjection);
            renderer.DrawDropped(new ProbeBlockItem(typeof(CutoutPlantBlock), "test:plant"),
                Matrix.CreateTranslation(0.45f, 0, 0), frontView, wideProjection);
            var mixed = new Color[128 * 128];
            target.GetData(mixed);
            if (!mixed.Where((_, i) => i % 128 < 45).Any(p => p.R > 20) ||
                !mixed.Where((_, i) => i % 128 is > 45 and < 83).Any(p => p.B > 20) ||
                !mixed.Where((_, i) => i % 128 > 83).Any(p => p.B > 20))
                throw new Exception("Mixed block models did not render together");
            var icon = renderer.GetIcon(cube);
            var iconPixels = new Color[icon.Width * icon.Height];
            icon.GetData(iconPixels);
            if (!iconPixels.Any(p => p.R > 100 && p.G < 30) || !iconPixels.Any(p => p.G > 100 && p.R < 30))
                throw new Exception("Block icon did not use per-face terrain textures");
            using var torchBlock = new BaseMod.Client.TorchBlock(scene);
            var torchTexture = torchBlock.GetChunkTexture();
            var torchPixels = new Color[torchTexture.Width * torchTexture.Height];
            torchTexture.GetData(torchPixels);
            if (torchTexture.Width <= 1 || !torchPixels.Any(p => p.A == 0) || !torchPixels.Any(p => p.A > 128))
                throw new Exception("Torch texture was missing or lacked its cutout");
        }
        finally
        {
            device.SetRenderTargets(previous);
            device.RasterizerState = rasterizer;
            device.DepthStencilState = depth;
            device.BlendState = blend;
            FaceTextureBlock.DisposeTextures();
            CutoutModelBlock.DisposeTexture();
        }
    }

    private void CheckShadowAnchor()
    {
        var type = typeof(ItemRenderer).Assembly.GetType("ModForge.Client.Rendering.SunShadowRenderer")!;
        using var renderer = (IDisposable)Activator.CreateInstance(type, game.GraphicsDevice)!;
        var render = type.GetMethod("Render")!;
        var effect = (Effect)type.GetField("effect", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(renderer)!;
        var camera = new ModForge.Client.Camera { Position = new Vector3(3, 10, 4) };
        var quality = ModForge.Client.GameSettings.Current.ShadowQuality;
        try
        {
            ModForge.Client.GameSettings.Current.ShadowQuality = ModForge.Client.ShadowQualityLevel.High;
            Matrix Render(float sun)
            {
                render.Invoke(renderer, [Array.Empty<ModForge.Client.World.Chunk>(), camera, sun, new GameTime()]);
                return effect.Parameters["LightViewProjection"].GetValueMatrix();
            }

            var original = Render(0.375f);
            camera.Position += new Vector3(4, 1, 2);
            if (Render(0.375f) != original)
                throw new Exception("Shadow projection moved while walking nearby");
            if (Render(0.385f) == original)
                throw new Exception("Shadow projection stopped following the sun");
            camera.Position += new Vector3(10, 0, 0);
            if (Render(0.375f) == original)
                throw new Exception("Shadow projection failed to follow distant camera movement");
            GameSettings.Current.ShadowQuality = ShadowQualityLevel.None;
            Render(0.75f);
            if (effect.Parameters["SunStrength"].GetValueSingle() != 0 ||
                effect.Parameters["ShadowStrength"].GetValueSingle() != 0 ||
                effect.Parameters["ViewProjection"].GetValueMatrix() != camera.View * camera.Projection)
                throw new Exception("Night-time local lighting shader parameters were not updated");
        }
        finally
        {
            ModForge.Client.GameSettings.Current.ShadowQuality = quality;
        }
    }

        sealed class ProbeBlockItem(Type type, string id) : Item
        {
            public override string Id => id;
            public override string Name => id;
            public override string Icon => "#";
            public override Color Color => Color.White;
            public override Type BlockType => type;
            public override void Use(GameScene scene) { }
        }

        sealed class LitModelItem(Texture2D texture) : Item
        {
            public override string Id => "test:model";
            public override string Name => Id;
            public override string Icon => "";
            public override Color Color => Color.White;
            public override IReadOnlyList<ItemPart> Model =>
                [new ItemPart(new Vector3(0.3f, 0.3f, 0.06f), new Vector3(0, 0.15f, 0), Color.White) { Texture = texture }];
            public override void Use(GameScene scene) { }
        }

        public sealed class LitProbeBlock(GameObject parent) : Block(parent), IChunkBatchedBlock
        {
            private static Texture2D? texture;
            public Texture2D GetChunkTexture()
            {
                if (texture != null) return texture;
                texture = new Texture2D(GraphicsDevice, 1, 1);
                texture.SetData([new Color(150, 150, 150)]);
                return texture;
            }
            public static void DisposeTexture() { texture?.Dispose(); texture = null; }
        }

        public sealed class FaceTextureBlock(GameObject parent) : Block(parent), IChunkBatchedBlock
        {
            private static Texture2D? red;
            private static Texture2D? green;
            public Texture2D GetChunkTexture() => GetChunkTexture(0);
            public Texture2D GetChunkTexture(int face)
            {
                if (red == null) { red = new Texture2D(GraphicsDevice, 1, 1); red.SetData([Color.Red]); }
                if (green == null) { green = new Texture2D(GraphicsDevice, 1, 1); green.SetData([Color.Lime]); }
                return face == 4 ? green : red;
            }
            public static void DisposeTextures() { red?.Dispose(); green?.Dispose(); red = green = null; }
        }

        public class CutoutModelBlock(GameObject parent) : Block(parent), IChunkBatchedBlock, ICustomChunkBlock
        {
            private static Texture2D? texture;
            public override bool IsTransparent => true;
            public override bool IsCutout => true;
            public Texture2D GetChunkTexture() => GetTexture(GraphicsDevice);
            public static Texture2D GetTexture(GraphicsDevice device)
            {
                if (texture != null) return texture;
                texture = new Texture2D(device, 2, 1);
                texture.SetData([Color.Blue, Color.Transparent]);
                return texture;
            }
            public IEnumerable<VertexPositionTexture> GetChunkVertices() =>
            [
                new(new(-0.2f, -0.4f, 0), new(0, 1)), new(new(0.2f, -0.4f, 0), new(1, 1)),
                new(new(0.2f, 0.4f, 0), new(1, 0)), new(new(-0.2f, -0.4f, 0), new(0, 1)),
                new(new(0.2f, 0.4f, 0), new(1, 0)), new(new(-0.2f, 0.4f, 0), new(0, 0))
            ];
            public static void DisposeTexture() { texture?.Dispose(); texture = null; }
        }

        public sealed class CutoutPlantBlock(GameObject parent) : Block(parent), IChunkBatchedBlock, ICrossedPlantBlock
        {
            public override bool IsTransparent => true;
            public override bool IsCutout => true;
            public Texture2D GetChunkTexture() => CutoutModelBlock.GetTexture(GraphicsDevice);
        }
}
