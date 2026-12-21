using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client;
using ModForge.Client.GUI;

using var game = new ModForge.Client.ModForge();
game.Components.Add(new GuiCheck(game));
game.Run();

sealed class GuiCheck(ModForge.Client.ModForge game) : GameComponent(game)
{
    public override void Update(GameTime time)
    {
        var parent = new GameObject(game);
        using var element = new TestElement(parent) { Bounds = new Rectangle(2, 2, 12, 12) };
        using var batch = new SpriteBatch(game.GraphicsDevice);
        using var target = new RenderTarget2D(game.GraphicsDevice, 16, 16);
        using var texture = new Texture2D(game.GraphicsDevice, 1, 1);
        texture.SetData([Color.Blue]);

        Color[] Render()
        {
            game.GraphicsDevice.SetRenderTarget(target);
            game.GraphicsDevice.Clear(Color.Transparent);
            batch.Begin(blendState: BlendState.Opaque, samplerState: SamplerState.PointClamp);
            element.Render(batch);
            batch.End();
            game.GraphicsDevice.SetRenderTarget(null);
            var pixels = new Color[16 * 16];
            target.GetData(pixels);
            return pixels;
        }

        static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        static Color Pixel(Color[] pixels, int x, int y) => pixels[y * 16 + x];

        var pixels = Render();
        Check(Pixel(pixels, 7, 7) == Color.Transparent, "default should have no background");

        element.BackgroundTexture = texture;
        pixels = Render();
        Check(Pixel(pixels, 7, 7) == Color.Blue, "texture without color");
        element.BorderRadius = 5;
        pixels = Render();
        Check(Pixel(pixels, 2, 2) == Color.Transparent && Pixel(pixels, 7, 7) == Color.Blue,
            "rounded texture");

        element.BackgroundTexture = null;
        element.BackgroundColor = Color.Red;
        element.BorderColor = Color.Green;
        element.BorderThickness = 2;
        element.BorderRadius = 5;
        pixels = Render();
        Check(Pixel(pixels, 2, 2) == Color.Transparent, "rounded corner");
        Check(Pixel(pixels, 7, 2) == Color.Green, "rounded border");
        Check(Pixel(pixels, 7, 7) == Color.Red, "rounded interior");

        element.BorderRadius = 0;
        pixels = Render();
        Check(Pixel(pixels, 2, 2) == Color.Green && Pixel(pixels, 4, 4) == Color.Red,
            "rectangular border thickness");

        element.BorderRadius = 100;
        element.BorderThickness = 100;
        pixels = Render();
        Check(Pixel(pixels, 2, 2) == Color.Transparent && Pixel(pixels, 7, 7) == Color.Green,
            "oversized radius and thickness");

        element.BorderRadius = -1;
        element.BorderThickness = -1;
        pixels = Render();
        Check(Pixel(pixels, 2, 2) == Color.Red, "negative radius and thickness");

        using var button = new Button(parent);
        using var input = new TextInput(parent);
        using var select = new SelectInput(parent);
        Check(button.BackgroundColor == Color.White && input.BorderThickness == 2 &&
              select.BackgroundColor == Color.Black * 0.4f, "control defaults");
        button.Texture = texture;
        Check(ReferenceEquals(button.BackgroundTexture, texture), "legacy texture alias");

        using var toggle = new BoolInput(parent) { Bounds = new Rectangle(2, 2, 12, 12) };
        int changes = 0;
        toggle.ValueChanged += _ => changes++;
        Check(!toggle.HandleInput(new Point(1, 1), true) && !toggle.Value, "outside toggle");
        Check(toggle.HandleInput(new Point(5, 5), true) && toggle.Value && changes == 1, "toggle on");
        toggle.HandleInput(new Point(5, 5), false);
        toggle.Value = true;
        Check(changes == 1, "duplicate change notification");
        toggle.Enabled = false;
        Check(!toggle.HandleInput(new Point(5, 5), true) && toggle.Value, "disabled toggle");

        Console.WriteLine("GUI element probe passed");
        game.Exit();
    }
}

sealed class TestElement(GameObject parent) : GUIElement(parent)
{
    public void Render(SpriteBatch batch)
    {
        DrawBackground(batch);
        DrawBorder(batch);
    }
}
