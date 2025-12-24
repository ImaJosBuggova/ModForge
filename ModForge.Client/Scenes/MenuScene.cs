using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.GUI;

namespace ModForge.Client.Scenes;

public class MenuScene(ModForge modForge) : Scene(modForge)
{
    public override void Initialize()
    {
        int halfWidth  = GraphicsDevice.Viewport.Width / 2;      // half screen width

        int x = halfWidth / 2;   // center horizontally
        int y = (GraphicsDevice.Viewport.Height - 375) / 2;  // center vertically

        Add(new Button(this)
        {
            Text = "Singleplayer",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50)
        });

        var mpBtn = new Button(this)
        {
            Text = "Multiplayer",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50)
        };
        mpBtn.OnClick += () => Game.Scene = new MultiplayerScene(Game);

        Add(mpBtn);
        
        Add(new Button(this)
        {
            Text = "Mods",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50)
        });

        Add(new Button(this)
        {
            Text = "Settings",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50)
        });

        var quitBtn = new Button(this)
        {
            Text = "Quit",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50)
        };
        quitBtn.OnClick += () => Game.Exit();
        Add(quitBtn);

        Game.IsMouseVisible = true;
    }

    public override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.CornflowerBlue);
        base.Draw(gameTime);
    }
}