import os
import subprocess
import tempfile
import unittest
from pathlib import Path
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[1]


class ChunkStreamingTests(unittest.TestCase):
    def test_radius_twenty_streams_all_empty_chunks(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary)
            client = escape(str(ROOT / "ModForge.Client" / "ModForge.Client.csproj"))
            (path / "Probe.csproj").write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
  <ItemGroup><ProjectReference Include="{client}" /></ItemGroup>
</Project>''')
            (path / "Program.cs").write_text('''using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client;
using ModForge.Client.Scenes;
using ModForge.Client.World;
using ModForge.Core;
using ModForge.Core.Network;

using var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
Client.Connect("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "Tester");
using var peer = listener.AcceptTcpClient();
var stream = peer.GetStream();
var requests = new ConcurrentQueue<(int x, int y, int z)>();
var server = Task.Run(() =>
{
    try
    {
        stream.HandlePacket();
        stream.SendPacket(new NetworkPacket(5, new PlayerTransformData { PositionY = 1 }.Serialize()));
        stream.SendPacket(new NetworkPacket(4, new PlayerHealthData { Health = 20, MaxHealth = 20 }.Serialize()));
        while (stream.HandlePacket() is { } packet)
        {
            if (packet.Code != 1) continue;
            var request = packet.AsType<ChunkRequestData>();
            requests.Enqueue((request.X, request.Y, request.Z));
            var chunk = new ChunkData { X = request.X, Y = request.Y, Z = request.Z, Size = 16 };
            if (request.X == 0 && request.Y == 0 && request.Z == 0)
            {
                chunk.TypeSet = ["ModForge.Client.Blocks.BasicBlock"];
                chunk.Blocks = [new BlockData()];
            }
            stream.SendPacket(new NetworkPacket(1, chunk.Serialize()));
        }
    }
    catch (IOException) { }
    catch (ObjectDisposedException) { }
});
using var game = new ModForge.Client.ModForge();
GameSettings.Current.RenderDistance = 20;
var scene = new GameScene(game);
game.Scene = scene;
game.Components.Add(new Check(game, scene, requests));
game.Run();
Client.Disconnect();
peer.Close();
server.GetAwaiter().GetResult();

sealed class Check(ModForge.Client.ModForge game, GameScene scene, ConcurrentQueue<(int x, int y, int z)> requests) : GameComponent(game)
{
    private readonly System.Diagnostics.Stopwatch deadline = System.Diagnostics.Stopwatch.StartNew();
    public override void Update(GameTime time)
    {
        if (deadline.Elapsed.TotalSeconds > 90) throw new Exception($"Streaming timed out after {requests.Count} requests");
        if (!scene.IsChunkReady(new Vector3(20 * 16 + 8, 24, 20 * 16 + 8))) return;
        var all = requests.ToArray();
        if (all.Length != 41 * 41 * 3 || all[0] != (0, 0, 0))
            throw new Exception($"Unexpected requests: {all.Length}, first {all[0]}");
        if (game.Components.Count > 20) throw new Exception("Empty chunks were added as game components");
        if (scene.Camera.FarPlane < MathF.Sqrt(2) * (20 * 16 + 15))
            throw new Exception($"Far plane is too close: {scene.Camera.FarPlane}");
        var chunk = scene.OfType<Chunk>().Single(chunk => chunk.Octree.Bounds.Min == Vector3.Zero);
        using var target = new RenderTarget2D(game.GraphicsDevice, 128, 128, false, SurfaceFormat.Color, DepthFormat.Depth24);
        var oldTargets = game.GraphicsDevice.GetRenderTargets();
        scene.Camera.AspectRatio = 1;
        scene.Camera.Rotation = Quaternion.Identity;
        scene.Camera.FieldOfView = 0.01f;
        foreach (float distance in new[] { 10f, 400f })
        {
            scene.Camera.Position = new Vector3(0, 0, distance);
            scene.ViewFrustum.Matrix = scene.Camera.View * scene.Camera.Projection;
            game.GraphicsDevice.SetRenderTarget(target);
            game.GraphicsDevice.Clear(Color.Magenta);
            game.GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            game.GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
            chunk.Draw(time);
            var pixels = new Color[128 * 128];
            target.GetData(pixels);
            if (!pixels.Any(pixel => pixel != Color.Magenta))
                throw new Exception($"Chunk did not render at distance {distance}");
        }
        game.GraphicsDevice.SetRenderTargets(oldTargets);
        game.Exit();
    }
}
''')
            environment = os.environ.copy()
            environment.update(SDL_VIDEODRIVER="offscreen", SDL_AUDIODRIVER="dummy", XDG_CONFIG_HOME=str(path / "config"))
            result = subprocess.run(["dotnet", "run", "--project", str(path / "Probe.csproj")],
                                    cwd=ROOT, env=environment, capture_output=True, text=True, timeout=150)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)


if __name__ == "__main__":
    unittest.main()