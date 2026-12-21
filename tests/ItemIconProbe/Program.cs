using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Rendering;
using ModForge.Client.Scenes;

using var game = new ModForge.Client.ModForge();
game.Components.Add(new IconCheck(game));
game.Run();

sealed class IconCheck(ModForge.Client.ModForge game) : GameComponent(game)
{
    public override void Update(GameTime time)
    {
        var scene = new GameScene(game);
        using var renderer = new ItemRenderer(scene);
        using var target = new RenderTarget2D(game.GraphicsDevice, 32, 32);
        var axe = new BaseMod.Client.Axe();
        if (!axe.Model.Any(part => part.Offset.Z < -0.15f) ||
            axe.Model.Any(part => Math.Abs(part.Offset.X) > 0.1f))
            throw new Exception("Axe blade is not aligned with the forward swing");
        var bow = new BaseMod.Client.Bow();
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
}
