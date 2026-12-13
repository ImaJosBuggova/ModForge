import os
import subprocess
import tempfile
import unittest
from pathlib import Path
from xml.sax.saxutils import escape


ROOT = Path(__file__).resolve().parents[1]


class ArrowEffectsTests(unittest.TestCase):
    def test_server_echo_and_offscreen_rendering(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)
            client = escape(str(ROOT / "ModForge.Client/ModForge.Client.csproj"))
            server = escape(str(ROOT / "ModForge.Server/ModForge.Server.csproj"))
            source = escape(str(ROOT / "tests/arrow_effects_probe.cs"))
            project = f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="{client}" AdditionalProperties="BuildLocalServer=false;BuildBaseMods=false" />
    <ProjectReference Include="{server}" AdditionalProperties="BuildBaseMods=false" />
    <Compile Include="{source}" />
  </ItemGroup>
</Project>'''
            (path / "Probe.csproj").write_text(project)
            environment = os.environ.copy()
            environment.update(SDL_VIDEODRIVER="offscreen", SDL_AUDIODRIVER="dummy", XDG_CONFIG_HOME=str(path / "config"))
            result = subprocess.run(["dotnet", "run", "--project", str(path / "Probe.csproj"),
                                     "-p:BuildLocalServer=false", "-p:BuildBaseMods=false"],
                                    capture_output=True, text=True, timeout=120, env=environment)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn("arrow effects passed", result.stdout)


if __name__ == "__main__":
    unittest.main()