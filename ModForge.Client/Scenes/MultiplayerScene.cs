using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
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

        ipInput = new TextInput(modForge)
        {
            Bounds = new Rectangle(x, y, width, 50),
            Text = "127.0.0.1"
        };
        AddObject2D(ipInput);
        
        y += 70;

        portInput = new TextInput(modForge)
        {
            Bounds = new Rectangle(x, y, width, 50),
            Text = "7777"
        };
        AddObject2D(portInput);

        y += 70;

        usernameInput = new TextInput(modForge)
        {
            Bounds = new Rectangle(x, y, width, 50),
            Text = "Coco"
        };
        AddObject2D(usernameInput);

        y += 70;

        var connectBtn = new Button(modForge)
        {
            Bounds = new Rectangle(x, y, width, 50),
            Texture = texture,
            Text = "Connect"
        };

        connectBtn.OnClick += () =>
        {
            var client = new Client(ipInput.Text, portInput.Text, usernameInput.Text);
            client.Connect();

            modForge.SetScene(new GameScene(modForge, client));
        };

        AddObject2D(connectBtn);

        base.Initialize();
    }

    public override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.CornflowerBlue);
        base.Draw(gameTime);
    }
}