using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.GUI;

namespace ModForge.Client.Scenes;

public class MenuScene(ModForge modForge) : Scene(modForge)
{
    public override void Initialize()
    {
        var vp = modForge.GraphicsDevice.Viewport;

        int width  = vp.Width / 2;      // half screen width

        int x = (vp.Width - width) / 2;   // center horizontally
        int y = (vp.Height - 300) / 2;  // center vertically

        var texture = new Texture2D(modForge.GraphicsDevice, 1, 1);
        texture.SetData([Color.White]);

        var singleplayerButton = new Button(modForge)
        {
            Text = "Singleplayer",
            Bounds = new Rectangle(x, y, width, 50),
            Texture = texture
        };

        //singleplayerButton.OnClick += () => modForge.SetScene(new SingleplayerScene(modForge));
        modForge.Components.Add(singleplayerButton);
        //AddObject2D(singleplayerButton);



        y += 75;

        var mpBtn = new Button(modForge)
        {
            Text = "Multiplayer",
            Bounds = new Rectangle(x, y, width, 50),
            Texture = texture
        };

        mpBtn.OnClick += () => modForge.SetScene(new MultiplayerScene(modForge));

        AddObject2D(mpBtn);

        y += 75;

        AddObject2D(new Button(modForge)
        {
            Text = "Mods",
            Bounds = new Rectangle(x, y, width, 50),
            Texture = texture
        });

        y += 75;

        AddObject2D(new Button(modForge)
        {
            Text = "Settings",
            Bounds = new Rectangle(x, y, width, 50),
            Texture = texture
        });

        y += 75;

        var quitButton = new Button(modForge)
        {
            Text = "Quit",
            Bounds = new Rectangle(x, y, width, 50),
            Texture = texture
        };

        quitButton.OnClick += () => modForge.Exit();

        AddObject2D(quitButton);

        base.Initialize();
    }

    public override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.CornflowerBlue);
        base.Draw(gameTime);
    }
}