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
        float scale = Math.Min(1f, Math.Min(game.GraphicsDevice.Viewport.Width / 620f, game.GraphicsDevice.Viewport.Height / 650f));
        float left = (game.GraphicsDevice.Viewport.Width - 620 * scale) / 2;
        float top = (game.GraphicsDevice.Viewport.Height - 650 * scale) / 2;
        void Click(float x, float y)
        {
            int screenX = (int)(left + x * scale), screenY = (int)(top + y * scale);
            input.Invoke(settings, new object[] { new KeyboardState(), new MouseState(screenX, screenY, 0, ButtonState.Pressed,
                ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released) });
            input.Invoke(settings, new object[] { new KeyboardState(), new MouseState(screenX, screenY, 0, ButtonState.Released,
                ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released) });
        }
        var tabs = (TabControl)typeof(GameMenu).GetField("settingsTabs", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(settings);
        Click(430, 100);
        if (tabs.SelectedIndex != 1) throw new Exception("Video settings tab was not selected");
        bool before = GameSettings.Current.VSync;
        Click(547, 278);
        if (GameSettings.Current.VSync == before || game.IsFixedTimeStep != GameSettings.Current.VSync)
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
        Click(175, 589);
        if (GameSettings.Current.RenderDistance != 2) throw new Exception("Reset did not restore render distance");
        if (!GameSettings.Current.VSync || !game.IsFixedTimeStep) throw new Exception("Reset did not restore VSync");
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