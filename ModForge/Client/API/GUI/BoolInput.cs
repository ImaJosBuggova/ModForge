using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace ModForge.Client.API.GUI;

public class BoolInput : GUIElement
{
    private SpriteBatch batch;
    private MouseState previousMouse;
    private bool value;

    public bool Value
    {
        get => value;
        set
        {
            if (this.value == value) return;
            this.value = value;
            ValueChanged?.Invoke(value);
        }
    }

    public Color CheckColor { get; set; } = new(90, 190, 166);
    public event Action<bool> ValueChanged;

    public BoolInput(GameObject parent) : base(parent)
    {
        BackgroundColor = new Color(16, 29, 39);
        BorderColor = GUITheme.Border;
        BorderThickness = 1;
        BorderRadius = 4;
    }

    protected override void LoadContent()
    {
        batch = new SpriteBatch(GraphicsDevice);
        previousMouse = Mouse.GetState();
        base.LoadContent();
    }

    public bool HandleInput(Point position, bool pressed)
    {
        if (!Enabled || !Visible || !pressed || !Bounds.Contains(position)) return false;
        Value = !Value;
        return true;
    }

    public override void Update(GameTime gameTime)
    {
        var mouse = Mouse.GetState();
        HandleInput(mouse.Position, mouse.LeftButton == ButtonState.Pressed &&
            previousMouse.LeftButton == ButtonState.Released);
        previousMouse = mouse;
    }

    public void Draw(SpriteBatch spriteBatch)
    {
        DrawBackground(spriteBatch);
        DrawBorder(spriteBatch);
        if (Value)
        {
            int inset = Math.Max(3, Math.Min(Bounds.Width, Bounds.Height) / 4);
            var inner = new Rectangle(Bounds.X + inset, Bounds.Y + inset,
                Math.Max(0, Bounds.Width - 2 * inset), Math.Max(0, Bounds.Height - 2 * inset));
            if (inner.Width > 0 && inner.Height > 0)
                spriteBatch.Draw(Utils.BlankTexture(GraphicsDevice), inner, CheckColor);
        }
    }

    public override void Draw(GameTime gameTime)
    {
        batch.Begin();
        Draw(batch);
        batch.End();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) batch?.Dispose();
        base.Dispose(disposing);
    }
}
