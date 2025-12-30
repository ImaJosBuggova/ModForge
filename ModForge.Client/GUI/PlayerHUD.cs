
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Scenes;

namespace ModForge.Client.GUI;

public class PlayerHUD(GameScene scene) : DrawableGameComponent(scene.Game)
{
    
    readonly SpriteBatch spriteBatch = new (scene.GraphicsDevice);

    Rectangle horizontalRect = new (scene.GraphicsDevice.Viewport.Width / 2 - 8, scene.GraphicsDevice.Viewport.Height / 2 - 1, 16, 2);
    Rectangle verticalRect = new (scene.GraphicsDevice.Viewport.Width / 2 - 1, scene.GraphicsDevice.Viewport.Height / 2 - 8, 2, 16);

    const int SlotCount = 10;
    const int SlotSize = 48;
    const int SlotPadding = 4;

    int scrollValue, lastScrollValue, scrollDelta, selectedSlot;

    public override void Update(GameTime gameTime)
    {
        scrollValue = Mouse.GetState().ScrollWheelValue;
        scrollDelta = lastScrollValue - scrollValue;

        if (scrollDelta > 0) selectedSlot = (selectedSlot + 1) % 10;
        if (scrollDelta < 0) selectedSlot = (selectedSlot + 9) % 10;

        if (Keyboard.GetState().IsKeyDown(Keys.D1)) selectedSlot = 0;

        lastScrollValue = scrollValue;
    }

    public override void Draw(GameTime gameTime)
    {
        spriteBatch.Begin();

        // draw hotbar
        int hotbarWidth = SlotCount * SlotSize + (SlotCount - 1) * SlotPadding;

        Vector2 hotbarPos = new(
            (GraphicsDevice.Viewport.Width - hotbarWidth) / 2,
            GraphicsDevice.Viewport.Height - SlotSize - 20
        );

        for (int i = 0; i < SlotCount; i++)
        {
            Vector2 pos = hotbarPos + new Vector2(
                i * (SlotSize + SlotPadding),
                0
            );

            Color color = (i == selectedSlot)
                ? Color.Yellow
                : Color.Gray;

            spriteBatch.Draw(
                Utils.BlankTexture(GraphicsDevice),
                new Rectangle((int)pos.X, (int)pos.Y, SlotSize, SlotSize),
                color * 0.8f
            );
        }

        // draw player health
        float healthPercent = ((Stat<int>)scene.Player.Stats["Health"]).Value / (float)20;

        Rectangle bg = new Rectangle(20, 20, 200, 20);
        Rectangle fg = new Rectangle(20, 20, (int)(200 * healthPercent), 20);

        spriteBatch.Draw(Utils.BlankTexture(GraphicsDevice), bg, Color.DarkRed);
        spriteBatch.Draw(Utils.BlankTexture(GraphicsDevice), fg, Color.Red);


        // draw crosshair
        
        spriteBatch.Draw(Utils.BlankTexture(GraphicsDevice), horizontalRect, Color.White);
        spriteBatch.Draw(Utils.BlankTexture(GraphicsDevice), verticalRect, Color.White);

        spriteBatch.End();
    }
}