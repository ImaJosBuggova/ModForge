using System;
using System.Net.Sockets;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.GUI;

namespace ModForge.Client.Scenes;

public class MultiplayerScene(ModForge modForge, string message = null) : Scene(modForge)
{
    TextInput ipInput, portInput;
    public override void Initialize()
    {
        int halfWidth = Math.Max(1, Math.Min(560, GraphicsDevice.Viewport.Width - 64));

        int x = (GraphicsDevice.Viewport.Width - halfWidth) / 2;
        int y = (GraphicsDevice.Viewport.Height - 375) / 2;  // center vertically
        Game.IsMouseVisible = true;
        Game.LockMouse = false;
        Add(new GUIPanel(this)
        {
            Bounds = new Rectangle(x - 24, y + 6, halfWidth + 48, 405),
            BackgroundColor = GUITheme.Surface, BorderColor = GUITheme.Border,
            BorderThickness = 1, BorderRadius = 14, DrawOrder = -1
        });
        Add(new GUIText(this) { Text = "MULTIPLAYER", Bounds = new Rectangle(x, y + 22, halfWidth, 30), Color = new Color(151, 221, 211) });

        ipInput = new TextInput(this)
        {
            Bounds = new Rectangle(x, y += 70, halfWidth, 50),
            Text = "127.0.0.1"
        };
        GUITheme.Style(ipInput);
        Add(ipInput);

        portInput = new TextInput(this)
        {
            Bounds = new Rectangle(x, y += 70, halfWidth, 50),
            Text = "7777"
        };
        GUITheme.Style(portInput);
        Add(portInput);

        var connectBtn = new Button(this)
        {
            Bounds = new Rectangle(x, y += 70, halfWidth, 50),
            Text = "Connect"
        };
        GUITheme.Style(connectBtn);

        var status = new GUIText(this)
        {
            Text = message ?? "",
            Bounds = new Rectangle(x, y + 145, halfWidth, 30),
            Color = Color.White
        };

        connectBtn.OnClick += () =>
        {
            if (!int.TryParse(portInput.Text, out int port) || port < 1 || port > 65535)
            {
                status.Text = "Invalid port";
                return;
            }
            try
            {
                Client.Connect(ipInput.Text, port, GameSettings.NormalizeUsername(GameSettings.Current.Username));
                Game.Scene = new GameScene(Game);
                Game.Components.Add(new SingleplayerSessionControls(Game, null));
            }
            catch (Exception exception) when (exception is SocketException or ArgumentException or System.IO.IOException)
            {
                status.Text = "Connection failed";
                Console.WriteLine($"Connection failed: {exception.Message}");
            }
        };

        Add(connectBtn);

        var backBtn = new Button(this)
        {
            Bounds = new Rectangle(x, y += 70, halfWidth, 50),
            Text = "Back"
        };
        GUITheme.Style(backBtn);
        backBtn.OnClick += () => Game.Scene = new MenuScene(Game);
        Add(backBtn);
        Add(status);

        base.Initialize();
    }

    public override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(GUITheme.Background);
        base.Draw(gameTime);
    }
}