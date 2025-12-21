using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.GUI;

namespace ModForge.Client.Scenes;

public class MultiplayerScene(ModForge modForge) : Scene(modForge)
{
    TextInput ipInput, portInput, usernameInput;
    public override void Initialize()
    {
        int halfWidth  = GraphicsDevice.Viewport.Width / 2;      // half screen width

        int x = halfWidth / 2;   // center horizontally
        int y = (GraphicsDevice.Viewport.Height - 375) / 2;  // center vertically

        ipInput = new TextInput(this)
        {
            Bounds = new Rectangle(x, y += 70, halfWidth, 50),
            Text = "127.0.0.1"
        };
        Add(ipInput);

        portInput = new TextInput(this)
        {
            Bounds = new Rectangle(x, y += 70, halfWidth, 50),
            Text = "7777"
        };
        Add(portInput);

        usernameInput = new TextInput(this)
        {
            Bounds = new Rectangle(x, y += 70, halfWidth, 50),
            Text = "Coco"
        };
        Add(usernameInput);

        var connectBtn = new Button(this)
        {
            Bounds = new Rectangle(x, y += 70, halfWidth, 50),
            Text = "Connect"
        };

        connectBtn.OnClick += () =>
        {
            var client = new Client(ipInput.Text, portInput.Text, usernameInput.Text);
            client.Connect();

            Game.Clear();
            Game.Add(new GameScene(Game, client));
        };

        Add(connectBtn);

        base.Initialize();
    }
}