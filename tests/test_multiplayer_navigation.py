import os
import subprocess
import tempfile
import unittest
from pathlib import Path
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[1]


class MultiplayerNavigationTests(unittest.TestCase):
    def test_exit_world_and_back_button(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary)
            client = escape(str(ROOT / "ModForge.Client" / "ModForge.Client.csproj"))
            (path / "Probe.csproj").write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><ProjectReference Include="{client}" /></ItemGroup>
</Project>''')
            (path / "Program.cs").write_text('''using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using ModForge.Client;
using ModForge.Client.GUI;
using ModForge.Client.Scenes;

using var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
Client.Connect("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "Tester");
using var peer = listener.AcceptTcpClient();
using var game = new ModForge.Client.ModForge();
game.Scene = new GameScene(game);
game.Components.Add(new SingleplayerSessionControls(game, null));
game.Components.Add(new ExitCheck(game, listener));
game.Run();
if (Client.IsConnected) throw new Exception("Client is still connected");

sealed class ExitCheck(ModForge.Client.ModForge game, TcpListener listener) : GameComponent(game)
{
    private int frames;
    public override void Update(GameTime time)
    {
        if (++frames < 5) return;
        var menu = game.Components.OfType<GameMenu>().Single();
        typeof(GameMenu).GetProperty("IsOpen").SetValue(menu, true);
        var controls = game.Components.OfType<SingleplayerSessionControls>().Single();
        if (!(bool)typeof(SingleplayerSessionControls).GetMethod("CanExit", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(controls, null))
            throw new Exception("Exit world is not available in multiplayer");
        typeof(SingleplayerSessionControls).GetMethod("ExitWorld", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(controls, new object[] { null });
        if (game.Scene is not MultiplayerScene || Client.IsConnected || !game.IsMouseVisible || game.LockMouse)
            throw new Exception("Exit world did not disconnect and return to multiplayer");
        var back = game.Components.OfType<Button>().Single(button => button.Text == "Back");
        ((Action)typeof(Button).GetField("OnClick", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(back)).Invoke();
        if (game.Scene is not MenuScene) throw new Exception("Back did not return to main menu");
        var settings = game.Components.OfType<GameMenu>().Single();
        settings.ShowSettings();
        var input = typeof(GameMenu).GetMethod("HandleInput", BindingFlags.NonPublic | BindingFlags.Instance);
        void Click(float x, float y)
        {
            float scale = Math.Min(1f, Math.Min(game.GraphicsDevice.Viewport.Width / 620f, game.GraphicsDevice.Viewport.Height / 700f));
            float left = (game.GraphicsDevice.Viewport.Width - 620 * scale) / 2;
            float top = (game.GraphicsDevice.Viewport.Height - 700 * scale) / 2;
            int screenX = (int)(left + x * scale), screenY = (int)(top + y * scale);
            input.Invoke(settings, new object[] { new KeyboardState(), new MouseState(screenX, screenY, 0, ButtonState.Pressed,
                ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released) });
            input.Invoke(settings, new object[] { new KeyboardState(), new MouseState(screenX, screenY, 0, ButtonState.Released,
                ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released) });
        }
        var tabs = (TabControl)typeof(GameMenu).GetField("settingsTabs", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(settings);
        Click(310, 100);
        if (tabs.SelectedIndex != 1) throw new Exception("Video settings tab was not selected");
        bool before = GameSettings.Current.VSync;
        Click(547, 278);
        if (GameSettings.Current.VSync == before || game.IsFixedTimeStep)
            throw new Exception("VSync checkbox did not apply the setting");
        Click(368, 330);
        if (GameSettings.Current.ShadowQuality != ShadowQualityLevel.Medium)
            throw new Exception("Shadow quality selector did not change");
        Click(368, 390);
        if (GameSettings.Current.TextureQuality != TextureQualityLevel.Medium)
            throw new Exception("Texture quality selector did not change");
        Click(547, 450);
        if (GameSettings.Current.AmbientOcclusion)
            throw new Exception("Ambient occlusion checkbox did not change");
        GameSettings.Current.RenderDistance = 2;
        Click(535, 208);
        if (GameSettings.Current.RenderDistance != 3) throw new Exception("Render distance did not increase");
        Click(367, 208);
        Click(367, 208);
        if (GameSettings.Current.RenderDistance != 2) throw new Exception("Render distance fell below minimum");
        GameSettings.Current.RenderDistance = 20;
        Click(535, 208);
        if (GameSettings.Current.RenderDistance != 20) throw new Exception("Render distance exceeded maximum");
        Click(368, 543);
        if (GameSettings.Current.MaxFps != 60) throw new Exception("FPS selector did not change");
        Click(450, 500);
        if (!(bool)typeof(GameMenu).GetField("displayPage", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(settings))
            throw new Exception("Display settings did not open");
        var gpu = (SelectInput)typeof(GameMenu).GetField("gpuInput", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(settings);
        if (gpu.Values.Count > 1)
        {
            Click(548, 328);
            if (GameSettings.Current.GraphicsDevice == "") throw new Exception("GPU choice was not stored");
        }
        string active = (string)typeof(GameMenu).GetField("activeRenderer", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(settings);
        if (string.IsNullOrEmpty(active) || active == "Unavailable") throw new Exception("Active GPU was not detected");
        Click(548, 268);
        if (GameSettings.Current.WindowMode != WindowMode.Borderless || !game.Window.IsBorderless ||
            !game.GraphicsDevice.PresentationParameters.IsFullScreen)
            throw new Exception("Borderless mode was not applied");
        Click(548, 268);
        if (GameSettings.Current.WindowMode != WindowMode.Fullscreen || game.Window.IsBorderless ||
            !game.GraphicsDevice.PresentationParameters.IsFullScreen)
            throw new Exception("Fullscreen mode was not applied");
        Click(548, 268);
        if (GameSettings.Current.WindowMode != WindowMode.Windowed || game.Window.IsBorderless ||
            game.GraphicsDevice.PresentationParameters.IsFullScreen)
            throw new Exception("Windowed mode was not restored");
        int previousWidth = GameSettings.Current.ResolutionWidth, previousHeight = GameSettings.Current.ResolutionHeight;
        Click(368, 208);
        if (GameSettings.Current.ResolutionWidth == previousWidth && GameSettings.Current.ResolutionHeight == previousHeight)
            throw new Exception("Resolution did not change");
        if (game.GraphicsDevice.Viewport.Width != GameSettings.Current.ResolutionWidth ||
            game.GraphicsDevice.Viewport.Height != GameSettings.Current.ResolutionHeight ||
            Math.Abs(game.Scene.Camera.AspectRatio - game.GraphicsDevice.Viewport.AspectRatio) > 0.001f)
            throw new Exception("Resolution or camera aspect was not applied");
        Click(170, 458);
        Click(480, 100);
        if (tabs.SelectedIndex != 2) throw new Exception("Gameplay settings tab was not selected");
        Click(548, 208);
        if (GameSettings.Current.MaxClientUps != 45) throw new Exception("UPS selector did not change");
        Click(368, 208);
        Click(368, 208);
        if (GameSettings.Current.MaxClientUps != 20) throw new Exception("UPS selector did not offer 20");
        Click(175, 643);
        if (GameSettings.Current.RenderDistance != 2) throw new Exception("Reset did not restore render distance");
        if (!GameSettings.Current.VSync || game.IsFixedTimeStep) throw new Exception("Reset did not restore VSync");
        if (GameSettings.Current.MaxClientUps != 30 || GameSettings.Current.MaxFps != 120)
            throw new Exception("Reset did not restore rate limits");
        if (GameSettings.Current.ShadowQuality != ShadowQualityLevel.High ||
            GameSettings.Current.TextureQuality != TextureQualityLevel.High || !GameSettings.Current.AmbientOcclusion)
            throw new Exception("Reset did not restore graphics quality");
        Client.Connect("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "Tester");
        using var secondPeer = listener.AcceptTcpClient();
        game.Scene = new GameScene(game);
        var disconnectedControls = new SingleplayerSessionControls(game, null);
        game.Components.Add(disconnectedControls);
        Client.Disconnect();
        disconnectedControls.Update(time);
        if (game.Scene is not MultiplayerScene ||
            !game.Components.OfType<GUIText>().Any(text => text.Text == "Disconnected from server."))
            throw new Exception("Unexpected multiplayer disconnect message or scene");
        game.Components.Add(new Finish(game));
    }
}

sealed class Finish(ModForge.Client.ModForge game) : GameComponent(game)
{
    private int frames;
    public override void Update(GameTime time) { if (++frames >= 5) game.Exit(); }
}
''')
            environment = os.environ.copy()
            environment.update(SDL_VIDEODRIVER="offscreen", SDL_AUDIODRIVER="dummy", XDG_CONFIG_HOME=str(path / "config"))
            result = subprocess.run(["dotnet", "run", "--project", str(path / "Probe.csproj")],
                                    cwd=ROOT, env=environment, capture_output=True, text=True, timeout=90)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)


if __name__ == "__main__":
    unittest.main()