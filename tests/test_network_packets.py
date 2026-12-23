import subprocess
import tempfile
import unittest
from pathlib import Path
from xml.sax.saxutils import escape


ROOT = Path(__file__).resolve().parents[1]


class NetworkPacketTests(unittest.TestCase):
    def test_packet_framing_and_low_latency_sockets(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary)
            client = escape(str(ROOT / "ModForge.Client/ModForge.Client.csproj"))
            server = escape(str(ROOT / "ModForge.Server/ModForge.Server.csproj"))
            (path / "Probe.csproj").write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="{client}" AdditionalProperties="BuildLocalServer=false;BuildBaseMods=false" />
    <ProjectReference Include="{server}" AdditionalProperties="BuildBaseMods=false" />
  </ItemGroup>
</Project>''')
            (path / "Program.cs").write_text('''using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using ModForge.Client;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server;

var ready = typeof(SingleplayerSession).GetMethod("IsServerReadyMessage", BindingFlags.Static | BindingFlags.NonPublic)!;
foreach (string line in new[] { "Server started", "Server started (tick limit: 20 TPS)" })
    if (!(bool)ready.Invoke(null, new object[] { line })!) throw new Exception($"Startup message rejected: {line}");
foreach (string line in new[] { "Server started (tick limit: 0 TPS)", "Server started (tick limit: 121 TPS)", "Server started unexpectedly" })
    if ((bool)ready.Invoke(null, new object[] { line })!) throw new Exception($"Invalid startup message accepted: {line}");
using var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
Client.Connect("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "Tester");
using var socket = listener.AcceptTcpClient();
socket.ReceiveTimeout = 5000;
var player = new NetworkPlayer(socket);
foreach (byte code in new byte[] { 1, ChunkBatchProtocol.RequestCode, ChunkBatchProtocol.AreaCode,
    BlockInteractionProtocol.UnloadCode })
    for (int i = 0; i < 10; i++)
        if (!player.TryAcceptPacket(code, 1)) throw new Exception($"Chunk packet {code} was rate limited");
if (!player.TryAcceptPacket(2, 1) || player.TryAcceptPacket(2, 1))
    throw new Exception("Movement packet rate limit changed");
var clientSocket = (TcpClient)typeof(Client).GetField("client", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
if (!clientSocket.NoDelay || !socket.NoDelay) throw new Exception("TCP_NODELAY is not enabled");
if (player.Stream.HandlePacket()?.Code != 0) throw new Exception("Missing login");
long expectedSent = 3 + Encoding.UTF8.GetByteCount("Tester");
foreach (int length in new[] { 0, 1, 1021, 1022, 65535 })
{
    byte[] data = Enumerable.Range(0, length).Select(i => (byte)i).ToArray();
    var send = Task.Run(() => Client.TrySend(new NetworkPacket(42, data)));
    var received = player.Stream.HandlePacket() ?? throw new Exception("Missing packet");
    if (!send.Result || received.Code != 42 || !received.Data.SequenceEqual(data))
        throw new Exception($"Packet mismatch at length {length}");
    expectedSent += 3 + length;
}
if (Client.TrafficBytes.sent != expectedSent) throw new Exception("Incorrect sent byte count");
if (player.Stream.BytesRead != expectedSent) throw new Exception("Server-side received byte count mismatch");
player.Stream.SendPacket(new NetworkPacket(43, new byte[1234]));
if (!SpinWait.SpinUntil(() => Client.TrafficBytes.received == 1237, 5000))
    throw new Exception("Incorrect received byte count");
if (player.Stream.BytesWritten != 1237) throw new Exception("Server-side sent byte count mismatch");
if (player.TrafficBytes != ((long)expectedSent, 1237L)) throw new Exception("NetworkPlayer traffic totals mismatch");
try
{
    Client.TrySend(new NetworkPacket(42, new byte[65536]));
    throw new Exception("Oversized packet accepted");
}
catch (ArgumentOutOfRangeException) { }
if (Client.TrafficBytes.sent != expectedSent) throw new Exception("Failed send counted as traffic");
Client.Disconnect();
Client.Connect("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "Next");
using var next = listener.AcceptTcpClient();
if (next.GetStream().HandlePacket()?.Code != 0 ||
    Client.TrafficBytes != (0L, 3L + Encoding.UTF8.GetByteCount("Next")))
    throw new Exception("Traffic counters did not reset for the new connection");
Client.Disconnect();
Console.WriteLine("network packet probe passed");
''')
            result = subprocess.run(
                ["dotnet", "run", "--project", str(path / "Probe.csproj"),
                 "-p:BuildLocalServer=false", "-p:BuildBaseMods=false"],
                cwd=ROOT, capture_output=True, text=True, timeout=120)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn("network packet probe passed", result.stdout)
