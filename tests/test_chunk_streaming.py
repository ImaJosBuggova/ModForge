import os
import subprocess
import tempfile
import unittest
from pathlib import Path
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[1]


class ChunkStreamingTests(unittest.TestCase):
    def test_vertical_streaming_and_distance_changes(self):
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
            if (request.X == 0 && (request.Y == 0 || request.Y == 3) && request.Z == 0)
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
GameSettings.Current.RenderDistance = 3;
var scene = new GameScene(game, loadInitialChunks: true);
game.Scene = scene;
game.Components.Add(new Check(game, scene, requests));
game.Run();
Client.Disconnect();
peer.Close();
server.GetAwaiter().GetResult();

sealed class Check(ModForge.Client.ModForge game, GameScene scene, ConcurrentQueue<(int x, int y, int z)> requests) : GameComponent(game)
{
    private readonly System.Diagnostics.Stopwatch deadline = System.Diagnostics.Stopwatch.StartNew();
    private int phase;
    public override void Update(GameTime time)
    {
        if (deadline.Elapsed.TotalSeconds > 90) throw new Exception($"Streaming timed out after {requests.Count} requests");
        if (phase == 3)
        {
            if (!scene.IsChunkReady(new Vector3(8, 4 * 16 + 8, 8))) return;
            var pending = (Queue<(int x, int y, int z)>)typeof(GameScene)
                .GetField("pendingChunks", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .GetValue(scene)!;
            if (!pending.Contains((20, 20, 20)) || !pending.Contains((-20, -20, -20)))
                throw new Exception("Maximum-distance vertical corners were not queued");
            if (scene.Camera.FarPlane < MathF.Sqrt(3) * (20 * 16 + 15))
                throw new Exception("Maximum-distance far plane is too close");
            game.Exit();
            return;
        }
        if (phase == 1)
        {
            if (scene.IsChunkReady(new Vector3(8, 3 * 16 + 8, 8))) return;
            GameSettings.Current.RenderDistance = 3;
            phase = 2;
            return;
        }
        if (phase == 2)
        {
            if (!scene.IsChunkReady(new Vector3(8, 3 * 16 + 8, 8))) return;
            if (requests.Count(request => request == (0, 3, 0)) != 2)
                throw new Exception("Unloaded vertical chunk was not requested again");
            GameSettings.Current.RenderDistance = 20;
            phase = 3;
            return;
        }
        if (!scene.IsChunkReady(new Vector3(3 * 16 + 8, 3 * 16 + 8, 3 * 16 + 8)) ||
            requests.Count < 7 * 7 * 7) return;
        var all = requests.ToArray();
        if (all.Length != 7 * 7 * 7 || all[0] != (0, 0, 0) ||
            all.Distinct().Count() != all.Length ||
            all.Take(27).Any(key => Math.Abs(key.x) > 1 || Math.Abs(key.y) > 1 || Math.Abs(key.z) > 1) ||
            !all.Contains((0, -3, 0)) || !all.Contains((0, 3, 0)))
            throw new Exception($"Unexpected requests: {all.Length}, first {all[0]}");
        var elevated = scene.OfType<Chunk>().Single(chunk => chunk.Octree.Bounds.Min == new Vector3(0, 48, 0));
        if (!elevated.Octree.Raycast(new Ray(new Vector3(0, 52, 0), Vector3.Down), 10, out _, out _))
            throw new Exception("Elevated chunk missing from collision/raycast geometry");
        if (game.Components.Count > 20) throw new Exception("Empty chunks were added as game components");
        if (scene.Camera.FarPlane < MathF.Sqrt(3) * (3 * 16 + 15))
            throw new Exception($"Far plane is too close: {scene.Camera.FarPlane}");
        var chunk = scene.OfType<Chunk>().Single(chunk => chunk.Octree.Bounds.Min == Vector3.Zero);
        using var target = new RenderTarget2D(game.GraphicsDevice, 128, 128, false, SurfaceFormat.Color, DepthFormat.Depth24);
        var oldTargets = game.GraphicsDevice.GetRenderTargets();
        scene.Camera.AspectRatio = 1;
        scene.Camera.Rotation = Quaternion.Identity;
        scene.Camera.FieldOfView = 0.01f;
        foreach (float distance in new[] { 10f, 60f })
        {
            scene.Camera.Position = new Vector3(0, 0, distance);
            scene.ViewFrustum.Matrix = scene.Camera.View * scene.Camera.Projection;
            scene.Draw(time);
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
        GameSettings.Current.RenderDistance = 2;
        phase = 1;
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