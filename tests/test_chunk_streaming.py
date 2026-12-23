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
            using System.Buffers.Binary;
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
var batchSizes = new ConcurrentQueue<int>();
var unloads = new ConcurrentQueue<(int x, int y, int z)>();
var sent = new HashSet<(int x, int y, int z)>();
using var initialReady = new ManualResetEventSlim();
var server = Task.Run(() =>
{
    try
    {
        int initialAttempts = 0;
        stream.HandlePacket();
        stream.SendPacket(new NetworkPacket(5, new PlayerTransformData { PositionY = 1 }.Serialize()));
        stream.SendPacket(new NetworkPacket(4, new PlayerHealthData { Health = 20, MaxHealth = 20 }.Serialize()));
        while (stream.HandlePacket() is { } packet)
        {
            if (packet.Code == BlockInteractionProtocol.UnloadCode)
            {
                var unloaded = packet.AsType<ChunkRequestData>();
                sent.Remove((unloaded.X, unloaded.Y, unloaded.Z));
                unloads.Enqueue((unloaded.X, unloaded.Y, unloaded.Z));
                continue;
            }
            if (packet.Code != ChunkBatchProtocol.AreaCode) continue;
            if (!ChunkBatchProtocol.TryReadAreaRequest(packet.Data, out int id, out int cx, out int cy, out int cz, out int radius))
                throw new Exception("Invalid chunk area request");
            var batch = (from x in Enumerable.Range(-radius, radius * 2 + 1)
                         from z in Enumerable.Range(-radius, radius * 2 + 1)
                         from y in Enumerable.Range(-radius, radius * 2 + 1)
                         orderby x * x + y * y + z * z
                         select new ChunkRequestData { X = cx + x, Y = cy + y, Z = cz + z }).ToArray();
            batchSizes.Enqueue(batch.Length);
            var snapshots = new List<byte[]>();
            foreach (var request in batch)
            {
                if (!sent.Add((request.X, request.Y, request.Z))) continue;
                requests.Enqueue((request.X, request.Y, request.Z));
                var chunk = new ChunkData { X = request.X, Y = request.Y, Z = request.Z, Size = 16 };
                if (request.X == 0 && (request.Y == 0 || request.Y == 13) && request.Z == 0)
                {
                    chunk.TypeSet = ["ModForge.Client.Blocks.BasicBlock"];
                    chunk.Blocks = [new BlockData()];
                }
                else
                {
                    continue;
                }
                snapshots.Add(chunk.Serialize());
                if (snapshots.Count == ChunkBatchProtocol.MaxChunks)
                {
                    stream.SendPacket(new NetworkPacket(ChunkBatchProtocol.ResponseCode, ChunkBatchProtocol.WriteResponse(snapshots)));
                    snapshots.Clear();
                }
            }
            if (snapshots.Count > 0)
                stream.SendPacket(new NetworkPacket(ChunkBatchProtocol.ResponseCode, ChunkBatchProtocol.WriteResponse(snapshots)));
            if (radius == 12 && !initialReady.IsSet)
            {
                var nearbyEmpty = (from x in Enumerable.Range(-1, 3)
                                   from y in Enumerable.Range(-1, 3)
                                   from z in Enumerable.Range(-1, 3)
                                   where x != 0 || y != 0 || z != 0
                                   select (x: cx + x, y: cy + y, z: cz + z)).ToArray();
                stream.SendPacket(new NetworkPacket(ChunkBatchProtocol.EmptyChunksCode,
                    ChunkBatchProtocol.WriteEmptyChunks(nearbyEmpty)));
                if (!initialReady.Wait(TimeSpan.FromSeconds(30)))
                    throw new Exception("Client did not prepare nearby chunks");
            }
            bool success = radius != 12 || ++initialAttempts > 1;
            stream.SendPacket(new NetworkPacket(ChunkBatchProtocol.AreaCode, ChunkBatchProtocol.WriteAreaResult(id, success)));
        }
    }
    catch (IOException) { }
    catch (ObjectDisposedException) { }
});
using var game = new ModForge.Client.ModForge();
GameSettings.Current.RenderDistance = 13;
GameSettings.Current.UpdateDistance = 12;
var scene = new GameScene(game, loadInitialChunks: true);
game.Scene = scene;
scene.Camera.Rotation = new Quaternion(1.5f, 0, 0, 1);
game.Components.Add(new Check(game, scene, requests, batchSizes, unloads, initialReady));
game.Run();
Client.Disconnect();
peer.Close();
server.GetAwaiter().GetResult();

sealed class Check(ModForge.Client.ModForge game, GameScene scene, ConcurrentQueue<(int x, int y, int z)> requests,
    ConcurrentQueue<int> batchSizes, ConcurrentQueue<(int x, int y, int z)> unloads,
    ManualResetEventSlim initialReady) : GameComponent(game)
{
    private readonly System.Diagnostics.Stopwatch deadline = System.Diagnostics.Stopwatch.StartNew();
    private int phase;
    public override void Update(GameTime time)
    {
        if (!initialReady.IsSet && scene.InitialChunksReady == GameScene.InitialChunkCount)
        {
            if (!scene.IsLoading) throw new Exception("Loading ended before the distance-12 area completed");
            initialReady.Set();
        }
        if (!scene.IsLoading && batchSizes.Count(size => size == 25 * 25 * 25) < 2)
            throw new Exception("Loading ended without retrying the failed initial area");
        if (deadline.Elapsed.TotalSeconds > 60) throw new Exception($"Streaming timed out in phase {phase} after {requests.Count} requests, loading={scene.IsLoading}");
        if (phase == 3)
        {
            if (!scene.IsChunkReady(new Vector3(8, 4 * 16 + 8, 8))) return;
            var pending = (HashSet<(int x, int y, int z)>)typeof(GameScene)
                .GetField("requestedChunks", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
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
            if (scene.IsChunkReady(new Vector3(8, 13 * 16 + 8, 8))) return;
            GameSettings.Current.RenderDistance = 13;
            phase = 2;
            return;
        }
        if (phase == 2)
        {
            if (!scene.IsChunkReady(new Vector3(8, 13 * 16 + 8, 8))) return;
            if (!unloads.Contains((0, 13, 1)))
                throw new Exception("Empty chunks were not unloaded on the server");
            if (requests.Count(request => request == (0, 13, 0)) != 2)
                throw new Exception("Unloaded vertical chunk was not requested again");
            GameSettings.Current.RenderDistance = 20;
            // Chunks outside the view are only streamed once the player looks at them.
            scene.Camera.Rotation = new Quaternion(1.5f, 0, 0, 1);
            phase = 3;
            return;
        }
        if (!scene.IsChunkReady(new Vector3(8, 13 * 16 + 8, 16 + 8)) ||
            !scene.IsChunkReady(new Vector3(8, 13 * 16 + 8, 8)) ||
            requests.Count < 27 * 27 * 27) return;
        var all = requests.ToArray();
        if (!batchSizes.Contains(27 * 27 * 27) || batchSizes.First() != 25 * 25 * 25)
            throw new Exception("Initial and complete chunk areas were not requested in order");
        if (all.Length != 27 * 27 * 27 || all[0] != (0, 0, 0) ||
            all.Distinct().Count() != all.Length ||
            all.Take(27).Any(key => Math.Abs(key.x) > 1 || Math.Abs(key.y) > 1 || Math.Abs(key.z) > 1) ||
            !all.Contains((0, -13, 0)) || !all.Contains((0, 13, 0)))
            throw new Exception($"Unexpected requests: {all.Length}, first {all[0]}");
        var elevated = scene.OfType<Chunk>().Single(chunk => chunk.Octree.Bounds.Min == new Vector3(0, 208, 0));
        if (!elevated.Octree.Raycast(new Ray(new Vector3(0, 212, 0), Vector3.Down), 10, out _, out _))
            throw new Exception("Elevated chunk missing from collision/raycast geometry");
        if (game.Components.Count > 20) throw new Exception("Empty chunks were added as game components");
        if (scene.OfType<Chunk>().Count() != 2)
            throw new Exception("Empty snapshots created chunk objects");
        var emptyPosition = (x: 16, y: 16, z: 16);
        var initialized = typeof(GameScene).GetMethod("IsChunkInitialized", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        if (!(bool)initialized.Invoke(scene, [emptyPosition])!)
            throw new Exception("Empty chunk is not initialized for block prediction");
        var apply = typeof(GameScene).GetMethod("ApplyBlockUpdate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        apply.Invoke(scene, [new BlockInteractionUpdate(16, 16, 16, "ModForge.Client.Blocks.BasicBlock", 20)]);
        var created = scene.OfType<Chunk>().Single(candidate => candidate.Octree.Bounds.Min == new Vector3(16, 16, 16));
        if (!created.Octree.Raycast(new Ray(new Vector3(16, 20, 16), Vector3.Down), 10, out _, out _))
            throw new Exception("Block update did not materialize an empty chunk");
        apply.Invoke(scene, [new BlockInteractionUpdate(16, 16, 16, "", 0)]);
        if (created.Octree.Raycast(new Ray(new Vector3(16, 20, 16), Vector3.Down), 10, out _, out _))
            throw new Exception("Block removal did not update a formerly empty chunk");
        if (scene.Camera.FarPlane < MathF.Sqrt(3) * (13 * 16 + 15))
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
        GameSettings.Current.RenderDistance = 12;
        scene.Camera.Rotation = new Quaternion(1.5f, 0, 0, 1);
        phase = 1;
    }
}
''')
            environment = os.environ.copy()
            environment.update(SDL_VIDEODRIVER="offscreen", SDL_AUDIODRIVER="dummy", XDG_CONFIG_HOME=str(path / "config"))
            result = subprocess.run(["dotnet", "run", "--project", str(path / "Probe.csproj")],
                                    cwd=ROOT, env=environment, capture_output=True, text=True, timeout=300)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)


if __name__ == "__main__":
    unittest.main()