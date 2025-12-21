using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.GUI;

namespace ModForge.Client.Scenes;

public class MultiplayerScene(ModForge modForge) : Scene(modForge)
{
    TextInput ipInput, portInput, usernameInput;
    public override void Initialize()
    {
        var vp = modForge.GraphicsDevice.Viewport;

        int width  = vp.Width / 2;      // half screen width

        int x = (vp.Width - width) / 2;   // center horizontally
        int y = (vp.Height - 100) / 2;  // center vertically

        var texture = new Texture2D(modForge.GraphicsDevice, 1, 1);
        texture.SetData([Color.White]);

        ipInput = new TextInput(this)
        {
            Bounds = new Rectangle(x, y += 70, width, 50),
            Text = "127.0.0.1"
        };
        Add(ipInput);
        //AddObject2D(ipInput);

        portInput = new TextInput(this)
        {
            Bounds = new Rectangle(x, y += 70, width, 50),
            Text = "7777"
        };
        //AddObject2D(portInput);

        usernameInput = new TextInput(this)
        {
            Bounds = new Rectangle(x, y += 70, width, 50),
            Text = "Coco"
        };
        //AddObject2D(usernameInput);

        var connectBtn = new Button(this)
        {
            Bounds = new Rectangle(x, y += 70, width, 50),
            Texture = texture,
            Text = "Connect"
        };

        connectBtn.OnClick += () =>
        {
            var client = new Client(ipInput.Text, portInput.Text, usernameInput.Text);
            client.Connect();

            modForge.Clear();
            modForge.Add(new GameScene(modForge, client));
            //modForge.Scene = ;
        };

        //AddObject2D(connectBtn);

        base.Initialize();
    }

    public override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.CornflowerBlue);
        base.Draw(gameTime);
    }
}