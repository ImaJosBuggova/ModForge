using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Scenes;

namespace ModForge.Client.GUI;

public class Button(GameObject parent) : Object2D(parent)
{
    public string Text;
    public SpriteFont Font;
    public Texture2D Texture = Utils.BlankTexture(parent.GraphicsDevice);

    public Color NormalColor = Color.White;
    public Color HoverColor = Color.LightGray;
    public Color PressColor = Color.Gray;
    public Color TextColor = Color.Black;

    public bool IsHovered { get; private set; }
    public bool IsPressed { get; private set; }

    private MouseState _prevMouse;

    SpriteBatch spriteBatch;

    public event Action OnClick;

    protected override void LoadContent()
    {
        spriteBatch = new SpriteBatch(GraphicsDevice);
        Font = Game.Content.Load<SpriteFont>("Orbitron");
        base.LoadContent();
    }

    public override void Update(GameTime gameTime)
    {
        var mouse = Microsoft.Xna.Framework.Input.Mouse.GetState();
        Point mousePos = mouse.Position;

        IsHovered = Bounds.Contains(mousePos);
        IsPressed = false;

        if (IsHovered)
        {
            if (mouse.LeftButton == ButtonState.Released && _prevMouse.LeftButton == ButtonState.Pressed) OnClick?.Invoke();
            if (mouse.LeftButton == ButtonState.Pressed) IsPressed = true;
        }

        _prevMouse = mouse;
    }

    public override void Draw(GameTime gameTime)
    {
        spriteBatch.Begin();
        
        spriteBatch.Draw(Texture, Bounds, IsPressed ? PressColor : (IsHovered ? HoverColor : NormalColor));

        // draw text centered
        if (!string.IsNullOrEmpty(Text))
        {
            Vector2 size = Font.MeasureString(Text);
            spriteBatch.DrawString(Font, Text, new (Bounds.X + (Bounds.Width - size.X) / 2, Bounds.Y + (Bounds.Height - size.Y) / 2), TextColor);
        }

        spriteBatch.End();
    }
}