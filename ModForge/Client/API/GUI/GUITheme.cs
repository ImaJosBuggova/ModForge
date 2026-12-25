using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.API;

namespace ModForge.Client.API.GUI;

public static class GUITheme
{
    public static readonly Color Background = new(12, 21, 31);
    public static readonly Color Surface = new(24, 39, 51);
    public static readonly Color Border = new(80, 130, 140);

    public static void Style(Button button)
    {
        button.BackgroundColor = new Color(40, 67, 78);
        button.BorderColor = Border;
        button.BorderThickness = 1;
        button.BorderRadius = 7;
        button.NormalColor = Color.White;
        button.HoverColor = new Color(190, 235, 230);
        button.PressColor = new Color(140, 190, 185);
        button.TextColor = Color.White;
    }

    public static void Style(TextInput input)
    {
        input.BackgroundColor = new Color(16, 29, 39);
        input.BorderColor = Border;
        input.BorderThickness = 1;
        input.BorderRadius = 7;
    }
}

public sealed class GUIPanel(GameObject parent) : GUIElement(parent)
{
    private SpriteBatch batch;

    protected override void LoadContent() => batch = new SpriteBatch(GraphicsDevice);

    public override void Draw(GameTime gameTime)
    {
        batch.Begin();
        Render(batch, Bounds);
        batch.End();
    }

    public void Render(SpriteBatch spriteBatch, Rectangle bounds)
    {
        DrawBackground(spriteBatch, bounds);
        DrawBorder(spriteBatch, bounds);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) batch?.Dispose();
        base.Dispose(disposing);
    }
}
