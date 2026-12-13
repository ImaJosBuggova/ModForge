import json
import shutil
import struct
import subprocess
import tempfile
import unittest
from pathlib import Path
from xml.sax.saxutils import escape

from test_server_tracking import ROOT, SERVER, ServerFixture, receive, send_packet


def weather_packet(name):
    encoded = name.encode("ascii")
    return struct.pack("<i", len(encoded)) + encoded


class WeatherNetworkTests(ServerFixture):
    def test_weather_commands_sync_and_persistence(self):
        alice, _, _ = self.connect("Alice")
        bob, _, _ = self.connect("Bob")
        self.assertEqual(receive(alice, 9), weather_packet("clear"))
        self.assertEqual(receive(bob, 9), weather_packet("clear"))
        for command in (b"/weather get", b"/weather set rain"):
            send_packet(bob, 8, command)
            receive(bob, 0, lambda data: b"permission" in data)

        self.server.stdin.write("/op Alice\n")
        self.server.stdin.flush()
        receive(alice, 0, lambda data: b"now an operator" in data)
        for command in (b"/weather", b"/weather get extra", b"/weather set"):
            send_packet(alice, 8, command)
            receive(alice, 0, lambda data: b"Usage:" in data)
        send_packet(alice, 8, b"/weather set unknown")
        receive(alice, 0, lambda data: b"Unknown weather" in data)
        send_packet(alice, 8, b"/weather set RAIN")
        for client in (alice, bob):
            self.assertEqual(receive(client, 9), weather_packet("rain"))
        send_packet(alice, 8, b"/weather get")
        receive(alice, 0, lambda data: data == b"Weather: rain.")
        send_packet(bob, 9, weather_packet("clear"))
        send_packet(bob, 8, b"/weather get")
        receive(bob, 0, lambda data: b"permission" in data)
        send_packet(alice, 8, b"/weather get")
        receive(alice, 0, lambda data: data == b"Weather: rain.")
        late, _, _ = self.connect("Late")
        self.assertEqual(receive(late, 9), weather_packet("rain"))

        self.stop_server()
        self.assertEqual(json.loads((self.database.parent / "weather.json").read_text()), "rain")
        self.start_server()
        alice, _, _ = self.connect("Alice")
        self.assertEqual(receive(alice, 9), weather_packet("rain"))
        self.server.stdin.write("/weather set clear\n")
        self.server.stdin.flush()
        self.assertEqual(receive(alice, 9), weather_packet("clear"))

    def test_mod_weather_discovery(self):
        self.stop_server()
        project = self.directory / "WeatherMod"
        project.mkdir()
        server = escape(str(SERVER))
        (project / "WeatherMod.csproj").write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><Reference Include="ModForge.Server"><HintPath>{server}</HintPath><Private>false</Private></Reference></ItemGroup>
</Project>''')
        (project / "Storm.cs").write_text('''using ModForge.Server;
public sealed class Storm : WeatherType { public override string Id => "example:storm"; }
''')
        result = subprocess.run(["dotnet", "build", str(project / "WeatherMod.csproj"), "-v:q"],
                                capture_output=True, text=True, timeout=60)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        mod_directory = self.directory / "Mods" / "WeatherMod"
        mod_directory.mkdir(parents=True)
        shutil.copy(project / "bin" / "Debug" / "net10.0" / "WeatherMod.dll", mod_directory)
        self.start_server()
        alice, _, _ = self.connect("Alice")
        receive(alice, 9)
        self.server.stdin.write("/weather set example:storm\n")
        self.server.stdin.flush()
        self.assertEqual(receive(alice, 9), weather_packet("example:storm"))
        self.stop_server()
        self.start_server()
        alice, _, _ = self.connect("Alice")
        self.assertEqual(receive(alice, 9), weather_packet("example:storm"))


class WeatherTrackerTests(unittest.TestCase):
    def test_tracker_rejects_malformed_packets_and_accepts_mod_types(self):
        with tempfile.TemporaryDirectory() as temporary:
            directory = Path(temporary)
            core = escape(str(ROOT / "ModForge.Core" / "ModForge.Core.csproj"))
            tracker = escape(str(ROOT / "ModForge.Client" / "World" / "WeatherTracker.cs"))
            (directory / "TrackerTest.csproj").write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><ProjectReference Include="{core}" /><Compile Include="{tracker}" /></ItemGroup>
</Project>''')
            (directory / "Program.cs").write_text('''using System;
using ModForge.Client.World;
using ModForge.Core.Network;
var tracker = new WeatherTracker();
void Check(bool condition) { if (!condition) throw new Exception("Weather tracker assertion failed"); }
Check(!tracker.Process(new NetworkPacket(7, Array.Empty<byte>())));
foreach (var payload in new[] { Array.Empty<byte>(), new byte[] { 255, 255, 255, 255 },
    new byte[] { 1, 0, 0, 0, 255 }, new byte[] { 1, 0, 0, 0, 97, 98 } })
    Check(tracker.Process(new NetworkPacket(WeatherData.PacketCode, payload)) && !tracker.HasWeather);
Check(tracker.Process(new NetworkPacket(WeatherData.PacketCode, new WeatherData { Type = "example:storm" }.Serialize())));
Check(tracker.HasWeather && tracker.Type == "example:storm");
tracker.Process(new NetworkPacket(WeatherData.PacketCode, new WeatherData { Type = "UPPER" }.Serialize()));
Check(tracker.Type == "example:storm");
''')
            result = subprocess.run(["dotnet", "run", "--project", str(directory / "TrackerTest.csproj")],
                                    capture_output=True, text=True, timeout=60)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)