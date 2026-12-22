using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Rendering;
using ModForge.Client.Scenes;
using System.Reflection;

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
                   bow, new BaseMod.Client.Arrow() })
        {
            var icon = renderer.GetIcon(item) ?? throw new Exception($"Missing {item.Id} icon");
            if (!ReferenceEquals(icon, renderer.GetIcon(item))) throw new Exception("Icon was not cached");
            var pixels = new Color[icon.Width * icon.Height];
            icon.GetData(pixels);
            if (pixels.Count(pixel => pixel.A > 0) < 100 || pixels.All(pixel => pixel.A > 0))
                throw new Exception($"Missing or opaque {item.Id} model");
            if (!game.GraphicsDevice.GetRenderTargets().Any(binding => binding.RenderTarget == target))
                throw new Exception("Render target was not restored");
            if (item is not (BaseMod.Client.Bow or BaseMod.Client.Arrow) && item.MaxDurability <= 0)
                throw new Exception("Missing client durability");
            if (item is BaseMod.Client.Arrow && item.Model.Count < 4)
                throw new Exception("Arrow is missing its shaft, tip, or fletching");
        }
        game.GraphicsDevice.SetRenderTarget(null);
        Console.WriteLine("Item icon probe passed");
        game.Exit();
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
        }
        finally
        {
            ModForge.Client.GameSettings.Current.ShadowQuality = quality;
        }
    }
}
