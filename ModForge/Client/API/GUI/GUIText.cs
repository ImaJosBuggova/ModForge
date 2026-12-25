using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.API;

namespace ModForge.Client.API.GUI;

public class GUIText(GameObject parent) : GUIElement(parent)
{
    public string Text;
    public SpriteFont Font;
    public Color Color = Color.White;
    SpriteBatch spriteBatch;

    protected override void LoadContent()
    {
        spriteBatch = new SpriteBatch(GraphicsDevice);
        Font = Game.Content.Load<SpriteFont>("Orbitron");
        base.LoadContent();
    }

    public override void Draw(GameTime gameTime)
    {
        spriteBatch.Begin();
        DrawBackground(spriteBatch);
        DrawBorder(spriteBatch);
        spriteBatch.DrawString(Font, Text, new Vector2(Bounds.X, Bounds.Y), Color);
        spriteBatch.End();
    }
}
