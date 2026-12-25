using System;
using System.Net;
using System.Net.Sockets;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client;
using ModForge.Client.GUI;

namespace ModForge.Client.App.Scenes;

public class MultiplayerScene(ModForge modForge, string message = null) : Scene(modForge)
{
    TextInput ipInput, portInput, botCountInput;
    private readonly LocalServerStressTest stressTest = new();
    private GUIText status;
    private Button stressButton;
    private bool showStressStatus;

    public override void Initialize()
    {
        int halfWidth = Math.Max(1, Math.Min(560, GraphicsDevice.Viewport.Width - 64));

        int x = (GraphicsDevice.Viewport.Width - halfWidth) / 2;
        int y = (GraphicsDevice.Viewport.Height - 550) / 2;
        Game.IsMouseVisible = true;
        Game.LockMouse = false;
        Add(new GUIPanel(this)
        {
            Bounds = new Rectangle(x - 24, y + 6, halfWidth + 48, 550),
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

        Add(new GUIText(this)
        {
            Text = $"Bot count (1-{LocalServerStressTest.MaxPlayerCount})",
            Bounds = new Rectangle(x, y += 52, halfWidth, 24),
            Color = Color.White
        });
        botCountInput = new TextInput(this)
        {
            Bounds = new Rectangle(x, y += 25, halfWidth, 50),
            Text = "200",
            MaxLength = 3,
            CharacterAllowed = char.IsDigit
        };
        GUITheme.Style(botCountInput);
        Add(botCountInput);

        var connectBtn = new Button(this)
        {
            Bounds = new Rectangle(x, y += 60, halfWidth, 50),
            Text = "Connect"
        };
        GUITheme.Style(connectBtn);

        status = new GUIText(this)
        {
            Text = message ?? "",
            Bounds = new Rectangle(x, y + 180, halfWidth, 45),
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

        stressButton = new Button(this)
        {
            Bounds = new Rectangle(x, y += 60, halfWidth, 50),
            Text = "Local stress test"
        };
        GUITheme.Style(stressButton);
        stressButton.OnClick += () =>
        {
            if (stressTest.IsRunning)
            {
                stressTest.Stop();
                showStressStatus = true;
                return;
            }

            if (!IPAddress.TryParse(ipInput.Text.Trim(), out var address) || !IPAddress.IsLoopback(address))
            {
                status.Text = "Stress test only connects to 127.0.0.1 or ::1.";
                return;
            }
            if (!int.TryParse(portInput.Text, out int port) || port < 1 || port > 65535)
            {
                status.Text = "Invalid port";
                return;
            }
            if (!int.TryParse(botCountInput.Text, out int botCount) ||
                botCount is < 1 or > LocalServerStressTest.MaxPlayerCount)
            {
                status.Text = $"Enter a bot count from 1 to {LocalServerStressTest.MaxPlayerCount}.";
                return;
            }

            try
            {
                stressTest.Start(address, port, botCount);
                showStressStatus = true;
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                status.Text = exception.Message;
            }
        };
        Add(stressButton);

        var backBtn = new Button(this)
        {
            Bounds = new Rectangle(x, y += 60, halfWidth, 50),
            Text = "Back"
        };
        GUITheme.Style(backBtn);
        backBtn.OnClick += () =>
        {
            stressTest.Stop();
            Game.Scene = new MenuScene(Game);
        };
        Add(backBtn);
        Add(status);

        base.Initialize();
    }

    public override void Update(GameTime gameTime)
    {
        if (showStressStatus)
        {
            status.Text = stressTest.Status;
            stressButton.Text = stressTest.IsRunning ? "Stop local stress test" : "Local stress test";
            botCountInput.Enabled = !stressTest.IsRunning;
        }
        base.Update(gameTime);
    }

    public override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(GUITheme.Background);
        base.Draw(gameTime);
    }
}