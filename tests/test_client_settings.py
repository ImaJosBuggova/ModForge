import json
import os
import subprocess
import tempfile
import unittest
from pathlib import Path
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[1]


class ClientSettingsTests(unittest.TestCase):
    def test_settings_survive_restart_and_bindings_swap(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)
            project = path / "SettingsCheck.csproj"
            reference = escape(str(ROOT / "ModForge.Client" / "ModForge.Client.csproj"))
            project.write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><ProjectReference Include="{reference}" /></ItemGroup>
</Project>''')
            (path / "Program.cs").write_text('''using System;
using Microsoft.Xna.Framework.Input;
using ModForge.Client;

GameSettings.Load();
if (GameSettings.NormalizeUsername("Builder_42") != "Builder_42" ||
    GameSettings.NormalizeUsername(" Čarobnjak 42 ") != "Čarobnjak 42" ||
    GameSettings.NormalizeUsername("Player\\n/op Other") != GameSettings.DefaultUsername ||
    GameSettings.NormalizeUsername("") != GameSettings.DefaultUsername ||
    GameSettings.NormalizeUsername(new string('a', GameSettings.MaxUsernameLength + 1)) != GameSettings.DefaultUsername)
    throw new Exception("Invalid username normalization");
if (args[0] == "write")
{
    GameSettings.Rebind("MoveForward", Keys.S);
    GameSettings.Rebind("Hit", MouseButton.Middle);
    GameSettings.Current.MouseSensitivity = 0.006f;
    GameSettings.Current.RenderDistance = 12;
    GameSettings.Current.UpdateDistance = 14;
    GameSettings.Current.ResolutionWidth = 1600;
    GameSettings.Current.ResolutionHeight = 900;
    GameSettings.Current.WindowMode = WindowMode.Borderless;
    GameSettings.Current.GraphicsDevice = "0000:01:00.0";
    GameSettings.Current.MaxClientUps = 45;
    GameSettings.Current.MaxFps = 30;
    GameSettings.Current.VSync = false;
    GameSettings.Current.AntiAliasingSamples = 4;
    GameSettings.Current.ShadowQuality = ShadowQualityLevel.Medium;
    GameSettings.Current.TextureQuality = TextureQualityLevel.Low;
    GameSettings.Current.AmbientOcclusion = false;
    GameSettings.Current.Username = "Builder_42";
    GameSettings.Save();
    if (GameSettings.LastError != null) throw new Exception(GameSettings.LastError);
}
else if (args[0] == "read")
{
    if (InputManager.Bindings["MoveForward"] is not Keys forward || forward != Keys.S ||
        InputManager.Bindings["MoveBackward"] is not Keys backward || backward != Keys.W ||
        InputManager.Bindings["Hit"] is not MouseButton hit || hit != MouseButton.Middle ||
        Math.Abs(GameSettings.Current.MouseSensitivity - 0.006f) > 0.00001f ||
        GameSettings.Current.Username != "Builder_42" || GameSettings.Current.RenderDistance != 12 || GameSettings.Current.UpdateDistance != 14 ||
        GameSettings.Current.ResolutionWidth != 1600 || GameSettings.Current.ResolutionHeight != 900 ||
        GameSettings.Current.WindowMode != WindowMode.Borderless || GameSettings.Current.GraphicsDevice != "0000:01:00.0" ||
        GameSettings.Current.VSync || GameSettings.Current.AntiAliasingSamples != 4 ||
        GameSettings.Current.MaxClientUps != 45 || GameSettings.Current.MaxFps != 30)
        throw new Exception("Settings did not survive restart");
    if (GameSettings.Current.ShadowQuality != ShadowQualityLevel.Medium ||
        GameSettings.Current.TextureQuality != TextureQualityLevel.Low || GameSettings.Current.AmbientOcclusion)
        throw new Exception("Graphics quality settings did not survive restart");
}
else if (args[0] == "legacy")
{
    if (GameSettings.Current.ShadowQuality != ShadowQualityLevel.None)
        throw new Exception("Legacy shadow setting was not migrated");
}
else if (args[0] == "rates")
{
    if (GameSettings.Current.MaxClientUps != 45 || GameSettings.Current.MaxFps != 120)
        throw new Exception("Legacy rate was not normalized to available options");
}
else if (args[0] == "distances")
{
    if (GameSettings.Current.RenderDistance != int.Parse(args[1]) || GameSettings.Current.UpdateDistance != int.Parse(args[2]))
        throw new Exception("Chunk distances were not clamped independently");
}
else if (args[0] == "msaa-invalid")
{
    if (GameSettings.Current.AntiAliasingSamples != 0)
        throw new Exception("Unsupported multisample count was not normalized");
}
else if (args[0] == "default-update")
{
    if (GameSettings.Current.UpdateDistance != 15)
        throw new Exception("Default update distance is not 15");
}
else if (GameSettings.Current.RenderDistance != int.Parse(args[0]))
    throw new Exception("Render distance was not clamped");
''')
            environment = os.environ.copy()
            config = path / "config"
            environment["XDG_CONFIG_HOME"] = str(config)
            subprocess.run(["dotnet", "build", str(project), "-v:q"], check=True, env=environment,
                           stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
            executable = path / "bin" / "Debug" / "net10.0" / "SettingsCheck.dll"
            subprocess.run(["dotnet", str(executable), "default-update"], check=True, env=environment)
            subprocess.run(["dotnet", str(executable), "write"], check=True, env=environment)
            settings = json.loads((path / "config" / "ModForge" / "client-settings.json").read_text())
            self.assertEqual(settings["Bindings"]["MoveForward"], "Key:S")
            self.assertEqual(settings["Username"], "Builder_42")
            self.assertEqual(settings["RenderDistance"], 12)
            self.assertEqual(settings["UpdateDistance"], 14)
            self.assertEqual(settings["ResolutionWidth"], 1600)
            self.assertEqual(settings["ResolutionHeight"], 900)
            self.assertEqual(settings["WindowMode"], 1)
            self.assertEqual(settings["GraphicsDevice"], "0000:01:00.0")
            self.assertNotIn("LightDistance", settings)
            self.assertEqual(settings["MaxClientUps"], 45)
            self.assertEqual(settings["MaxFps"], 30)
            self.assertFalse(settings["VSync"])
            self.assertEqual(settings["AntiAliasingSamples"], 4)
            self.assertEqual(settings["ShadowQuality"], int(2))
            self.assertEqual(settings["TextureQuality"], int(0))
            self.assertFalse(settings["AmbientOcclusion"])
            subprocess.run(["dotnet", str(executable), "read"], check=True, env=environment)
            settings.pop("UpdateDistance")
            (config / "ModForge" / "client-settings.json").write_text(json.dumps(settings))
            subprocess.run(["dotnet", str(executable), "default-update"], check=True, env=environment)
            settings["UpdateDistance"] = 14
            settings["LightDistance"] = 0
            (config / "ModForge" / "client-settings.json").write_text(json.dumps(settings))
            subprocess.run(["dotnet", str(executable), "read"], check=True, env=environment)
            settings.pop("ShadowQuality")
            settings["SunShadows"] = False
            (config / "ModForge" / "client-settings.json").write_text(json.dumps(settings))
            subprocess.run(["dotnet", str(executable), "legacy"], check=True, env=environment)
            settings["AntiAliasingSamples"] = 3
            (config / "ModForge" / "client-settings.json").write_text(json.dumps(settings))
            subprocess.run(["dotnet", str(executable), "msaa-invalid"], check=True, env=environment)
            settings["AntiAliasingSamples"] = 4
            settings["MaxClientUps"] = 70
            settings["MaxFps"] = 999
            (config / "ModForge" / "client-settings.json").write_text(json.dumps(settings))
            subprocess.run(["dotnet", str(executable), "rates"], check=True, env=environment)
            for value, expected in ((0, 12), (999, 20)):
                settings["RenderDistance"] = value
                settings["UpdateDistance"] = 999 if value == 0 else 0
                (config / "ModForge" / "client-settings.json").write_text(json.dumps(settings))
                subprocess.run(["dotnet", str(executable), str(expected)], check=True, env=environment)
                subprocess.run(["dotnet", str(executable), "distances", str(expected), "20" if value == 0 else "12"], check=True, env=environment)


if __name__ == "__main__":
    unittest.main()