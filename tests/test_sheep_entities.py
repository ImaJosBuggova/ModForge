import subprocess
import tempfile
import struct
import unittest
from pathlib import Path
from xml.sax.saxutils import escape
from test_server_tracking import ServerFixture, receive, send_packet

ROOT = Path(__file__).resolve().parents[1]


class SheepEntityTests(unittest.TestCase):
    def test_service_commands_visibility_and_persistence(self):
        with tempfile.TemporaryDirectory() as temporary:
            directory = Path(temporary)
            server = escape(str(ROOT / "ModForge.Server" / "ModForge.Server.csproj"))
            (directory / "Probe.csproj").write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
  <ItemGroup><ProjectReference Include="{server}" AdditionalProperties="BuildBaseMods=false" /></ItemGroup>
</Project>''')
            (directory / "Program.cs").write_text(r'''using System.Net;
using System.Net.Sockets;
using System.Numerics;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server;
using ModForge.Server.Model;

void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
using var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
using var client = new TcpClient();
client.Connect((IPEndPoint)listener.LocalEndpoint);
using var accepted = listener.AcceptTcpClient();
client.ReceiveTimeout = 3000;
var observer = new NetworkPlayer(accepted) { Player = new Player { Username = "Alice" }, HasTransform = true,
    Transform = new PlayerTransformData { PositionY = 2 } };
Server.Players.TryAdd(observer, 0);
var factory = new DbFactory(Path.Combine(args[0], "world.db"));
var geometry = new WorldGeometry(factory, new EmptyWorld());
var entities = new EntityService(factory, geometry);
int radius = 2;
entities.RenderDistance = _ => radius;
Check(entities.SummonSheep(new Vector3(32, 2, 0), out _), "summon");
var packet = client.GetStream().HandlePacket();
Check(packet?.Code == EntityProtocol.State && packet.Data.Length == 21, "state packet");
var sheep = packet.AsType<EntityStateData>();
Check(sheep.Id > 0 && sheep.Kind == EntityProtocol.Sheep && sheep.PositionX == 32, "state contents");
observer.Transform = new PlayerTransformData { PositionX = -16, PositionY = 2 };
entities.RefreshObserver(observer);
packet = client.GetStream().HandlePacket();
Check(packet?.Code == EntityProtocol.Removal && packet.AsType<EntityRemovalData>().Id == sheep.Id, "removal packet");
radius = 3;
entities.RefreshObserver(observer);
Check(client.GetStream().HandlePacket()?.Code == EntityProtocol.State, "expanded view range");
entities.ForgetObserver(observer);
entities = new EntityService(factory, geometry);
entities.RenderDistance = _ => 3;
entities.RefreshObserver(observer);
packet = client.GetStream().HandlePacket();
Check(packet?.Code == EntityProtocol.State && packet.AsType<EntityStateData>().Id == sheep.Id, "restored sheep");
Check(!entities.SummonSheep(new Vector3(float.NaN, 0, 0), out _), "invalid position accepted");
var blocked = new EntityService(factory, new WorldGeometry(factory, new BlockedWorld()));
Check(!blocked.SummonSheep(new Vector3(0, 0, 0), out _), "obstructed position accepted");

var commands = new ServerCommands(new DirectoryInfo(args[0]));
Vector3? destination = null;
commands.RegisterEntities(entities, (target, position) => { Check(target == observer, "wrong target"); destination = position; });
commands.Execute("/tp Alice 1 2 3", observer);
Check(destination == null, "non-operator teleported");
Check(client.GetStream().HandlePacket()?.Code == ChatProtocol.ServerMessage, "permission reply");
commands.GrantOperator("Alice");
commands.Execute("/tp Alice NaN 2 3", observer);
Check(destination == null, "NaN teleport accepted");
client.GetStream().HandlePacket();
commands.Execute("/tp Alice 20000000,2,-20000000", observer);
Check(destination == new Vector3(10000000, 2, -10000000), "teleport clamp");
client.GetStream().HandlePacket();
commands.Execute("/summon sheep", null);
commands.Execute("/summon sheep 1 2 3", null);
packet = client.GetStream().HandlePacket();
Check(packet?.Code == EntityProtocol.State, "console summon");
commands.Execute("/summon sheep", observer);
packet = client.GetStream().HandlePacket();
Check(packet?.Code == EntityProtocol.State && packet.AsType<EntityStateData>().PositionX == -16, "summon at issuer");
Check(client.GetStream().HandlePacket()?.Code == ChatProtocol.ServerMessage, "summon reply");
entities.ForgetObserver(observer);
Server.Players.TryRemove(observer, out _);

class EmptyWorld : WorldGen
{
    public override List<Block> GetChunkBlocks(int x, int y, int z) => new();
}
class BlockedWorld : WorldGen
{
    public override List<Block> GetChunkBlocks(int x, int y, int z) =>
        x == 0 && y == 0 && z == 0 ? new() { new Block { X = 0, Y = 0, Z = 0 } } : new();
}
''')
            result = subprocess.run(["dotnet", "run", "--project", str(directory / "Probe.csproj"),
                                     "-p:BuildBaseMods=false", "--", str(directory)],
                                    capture_output=True, text=True, timeout=120)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)


class SheepNetworkTests(ServerFixture):
    def test_vertical_visibility_tracks_render_distance(self):
        alice, _, _ = self.connect("Alice")
        self.server.stdin.write("/op Alice\n")
        self.server.stdin.flush()
        receive(alice, 0, lambda payload: b"operator" in payload)
        send_packet(alice, 8, b"/summon sheep 0 48 0")
        receive(alice, 0, lambda payload: b"Summoned sheep" in payload)
        send_packet(alice, 15, bytes((3,)))
        entity_id, _, _, y, _ = struct.unpack("<qBfff", receive(alice, 20))
        self.assertEqual(y, 48)
        send_packet(alice, 15, bytes((2,)))
        self.assertEqual(struct.unpack("<q", receive(alice, 21))[0], entity_id)

    def test_summon_visibility_and_teleport(self):
        alice, _, _ = self.connect("Alice")
        self.server.stdin.write("/op Alice\n")
        self.server.stdin.flush()
        receive(alice, 0, lambda payload: b"operator" in payload)
        send_packet(alice, 8, b"/summon sheep 48 1 0")
        receive(alice, 0, lambda payload: b"Summoned sheep" in payload)
        send_packet(alice, 15, bytes((3,)))
        entity = receive(alice, 20)
        entity_id, kind, x, y, z = struct.unpack("<qBfff", entity)
        self.assertEqual((kind, x, y, z), (1, 48, 1, 0))
        send_packet(alice, 15, bytes((2,)))
        self.assertEqual(struct.unpack("<q", receive(alice, 21))[0], entity_id)
        send_packet(alice, 8, b"/tp Alice 48,1,0")
        correction = receive(alice, 6)
        self.assertEqual(struct.unpack_from("<5f", correction, 4)[:3], (48, 1, 0))
        send_packet(alice, 6, correction[:4])
        self.assertEqual(struct.unpack("<q", receive(alice, 20)[:8])[0], entity_id)


if __name__ == "__main__":
    unittest.main()