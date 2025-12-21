using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.GUI;

namespace ModForge.Client.Scenes;

public class MenuScene(ModForge modForge) : Scene(modForge)
{
    //List<Button> buttons = [];

    public override void Initialize()
    {
        var vp = modForge.GraphicsDevice.Viewport;

        int halfWidth  = modForge.GraphicsDevice.Viewport.Width / 2;      // half screen width

        int x = halfWidth / 2;   // center horizontally
        int y = (modForge.GraphicsDevice.Viewport.Height - 375) / 2;  // center vertically
        var texture = new Texture2D(modForge.GraphicsDevice, 1, 1);
        texture.SetData([Color.White]);

        Add(new Button(this)
        {
            Text = "Singleplayer",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50),
            Texture = texture
        });

        var mpBtn = new Button(this)
        {
            Text = "Multiplayer",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50),
            Texture = texture
        };
        mpBtn.OnClick += () =>
        {
            modForge.Clear();
            var mpScene = new MultiplayerScene(modForge);
            mpScene.Initialize();
            modForge.Add(mpScene);
        };

        Add(mpBtn);
        
        Add(new Button(this)
        {
            Text = "Mods",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50),
            Texture = texture
        });

        Add(new Button(this)
        {
            Text = "Settings",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50),
            Texture = texture
        });

        Add(new Button(this)
        {
            Text = "Quit",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50),
            Texture = texture
        });

        modForge.IsMouseVisible = true;
    }

    public override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.CornflowerBlue);
        base.Draw(gameTime);
    }

    // protected override void UnloadContent()
    // {
        
    //     base.UnloadContent();
    // }

    // protected override void Dispose(bool disposing)
    // {
    //     foreach (var button in buttons) Game.Components.Remove(button);
    //     base.Dispose(disposing);
    // }
}