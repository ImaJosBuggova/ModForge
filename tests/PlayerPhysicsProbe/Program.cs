using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;
using ModForge.Client.World;
using ModForge.Core;
using ModForge.Core.Network;

using var game = new ModForge.Client.ModForge();
var scene = new GameScene(game);
game.Scene = scene;
game.Components.Add(new PhysicsCheck(game, scene));
game.Run();

sealed class PhysicsCheck(ModForge.Client.ModForge game, GameScene scene) : GameComponent(game)
{
    private bool checkedMovement;

    public override void Update(GameTime gameTime)
    {
        if (checkedMovement || scene.Player?.Physics == null) return;

        var data = new ChunkData { X = 0, Y = 0, Z = 0, Size = 16 };
        var chunk = new Chunk(scene, data.Serialize());
        scene.Add(chunk);
        var loaded = (HashSet<(int, int, int)>)typeof(GameScene)
            .GetField("loadedChunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        var chunks = (Dictionary<(int, int, int), Chunk>)typeof(GameScene)
            .GetField("chunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        for (int x = -2; x <= 2; x++)
        for (int y = -2; y <= 2; y++)
        for (int z = -2; z <= 2; z++) loaded.Add((x, y, z));
        chunks.Add((0, 0, 0), chunk);

        var lodChunk = new Chunk(scene, new ChunkData { X = 1, Size = 16, LodCellSize = 4 }.Serialize());
        chunks.Add((1, 0, 0), lodChunk);
        scene.Add(lodChunk);
        scene.Player.Position = new Vector3(14.5f, 4, 4);
        scene.Player.Physics.MoveHorizontal(new Vector3(1, 0, 0));
        if (scene.Player.Position.X is < 15.19f or > 15.201f)
            throw new Exception($"Player entered protruding LOD boundary: X={scene.Player.Position.X}");
        scene.Remove(lodChunk);
        chunks.Remove((1, 0, 0));
        var pendingChunk = new Chunk(scene, new ChunkData
        {
            X = 1, Size = 16, TypeSet = [typeof(BasicBlock).FullName!],
            Blocks = [new BlockData { X = 0, Y = 4, Z = 4 }]
        }.Serialize());
        chunks.Add((1, 0, 0), pendingChunk);
        scene.Add(pendingChunk);
        scene.Player.Physics.MoveHorizontal(new Vector3(1, 0, 0));
        if (scene.Player.Position.X > 15.201f)
            throw new Exception("Player entered a chunk before its collision blocks were initialized");
        scene.Remove(pendingChunk);
        chunks.Remove((1, 0, 0));
        scene.Player.Physics.MoveHorizontal(new Vector3(1, 0, 0));
        if (scene.Player.Position.X < 16.19f)
            throw new Exception("Loaded empty chunk blocked movement after LOD replacement");

        loaded.Remove((-1, 0, 0));
        scene.Player.Position = new Vector3(1, 4, 4);
        scene.Player.Physics.MoveHorizontal(new Vector3(-1, 0, 0));
        if (scene.Player.Position.X is < 0.799f or > 0.811f)
            throw new Exception($"Player entered missing negative boundary: X={scene.Player.Position.X}");
        loaded.Add((-1, 0, 0));

        foreach (byte y in new byte[] { 1, 2, 3 })
        {
            var block = new BasicBlock(chunk) { Position = new Vector3(0, y, 0) };
            chunk.Octree.Insert(block);
        }

        scene.Player.Position = new Vector3(0, 0.6f, 2);
        scene.Player.Physics.MoveHorizontal(new Vector3(0, 0, -3));
        if (scene.Player.Position.Z is <= 0.7f or >= 0.9f)
            throw new Exception($"Player tunneled through the wall or stopped too early: Z={scene.Player.Position.Z}");

        var edgeChunk = new Chunk(scene, new ChunkData { X = 1, Y = 0, Z = 0, Size = 16 }.Serialize());
        scene.Add(edgeChunk);
        var intersecting = typeof(GameScene).GetMethod("ChunksIntersecting", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var edgeBounds = new BoundingBox(new Vector3(15.6f, 1, 4), new Vector3(15.8f, 2, 4));
        IEnumerable<Chunk> Query() => (IEnumerable<Chunk>)intersecting.Invoke(scene, [edgeBounds])!;
        if (!Query().Contains(chunk) || !Query().Contains(edgeChunk))
            throw new Exception("Spatial chunk index missed a boundary chunk");
        edgeChunk.Octree.Insert(new BasicBlock(edgeChunk) { Position = new Vector3(16, 1, 4) });
        scene.Player.Position = new Vector3(15, 0.6f, 4);
        scene.Player.Physics.MoveHorizontal(new Vector3(0.6f, 0, 0));
        if (scene.Player.Position.X is < 15.19f or > 15.201f)
            throw new Exception($"Missed block extending across chunk edge: X={scene.Player.Position.X}");

        edgeChunk.Octree.Insert(new BasicBlock(edgeChunk) { Position = new Vector3(17, 0, 5) });
        scene.Player.Position = new Vector3(17, 0.5f, 5);
        scene.Player.Physics.MoveHorizontal(new Vector3(0.4f, 0, 0));
        if (scene.Player.Position.X < 17.39f)
            throw new Exception($"Sliding at a touching block surface was blocked: X={scene.Player.Position.X}");
        scene.Remove(edgeChunk);
        if (Query().Contains(edgeChunk)) throw new Exception("Removed chunk remained in spatial index");

        chunk.Octree.Insert(new BasicBlock(chunk) { Position = new Vector3(4, 1, 0) });
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        Client.Connect("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "Physics");
        using var peer = listener.AcceptTcpClient();
        peer.GetStream().ReadTimeout = 2000;
        peer.GetStream().HandlePacket();
        scene.Player.NetworkSync.Reset(scene.Player.Position, Quaternion.Identity);
        scene.Player.NetworkSync.Update(1);
        scene.Player.NetworkSync.SendTransform(scene.Player.Position, Quaternion.Identity);
        if (peer.Client.Poll(100_000, SelectMode.SelectRead))
            throw new Exception("Unchanged transform sent an unnecessary packet");
        var rotated = new Quaternion(0.1f, 0, 0, 0);
        scene.Player.NetworkSync.SendTransform(scene.Player.Position, rotated);
        if (peer.GetStream().HandlePacket()?.Code != 2)
            throw new Exception("Changed rotation was not sent");
        var clearStart = new Vector3(4, 1.4f, 1.5f);
        scene.Player.NetworkSync.Reset(clearStart, Quaternion.Identity);
        scene.Player.Position = new Vector3(4, 1.4f, 1.2f);
        scene.Player.NetworkSync.EnsurePath(clearStart);
        if (peer.Available != 0) throw new Exception("Clear movement sent an unnecessary checkpoint");
        var beforeJump = new Vector3(4, 1.4f, 1f);
        var aboveWall = new Vector3(4, 1.6f, 1f);
        scene.Player.NetworkSync.Reset(beforeJump, Quaternion.Identity);
        scene.Player.Position = new Vector3(4, 1.6f, 0.7f);
        scene.Player.NetworkSync.EnsurePath(aboveWall);
        var checkpoint = peer.GetStream().HandlePacket() ?? throw new Exception("Missing movement checkpoint");
        var transform = checkpoint.AsType<PlayerTransformData>();
        if (checkpoint.Code != 2 || Vector3.Distance(new Vector3(transform.PositionX, transform.PositionY, transform.PositionZ), aboveWall) > 0.001f)
            throw new Exception("Jump checkpoint did not preserve the path over the block");
        var rayTree = new OctreeNode(new BoundingBox(Vector3.Zero, new Vector3(16)));
        var far = new BasicBlock(chunk) { Position = new Vector3(2, 2, 12) };
        var near = new BasicBlock(chunk) { Position = new Vector3(2, 2, 4) };
        rayTree.Insert(far);
        rayTree.Insert(near);
        if (!rayTree.Raycast(new Ray(new Vector3(2, 2, 15), Vector3.Forward), 20, out var first, out _) ||
            first != far ||
            !rayTree.Raycast(new Ray(new Vector3(2, 2, 0), Vector3.Backward), 20, out var second, out _) ||
            second != near)
            throw new Exception("Raycast did not select the nearest block in both directions");

        scene.Remove(chunk);
        var players = (IDictionary)typeof(GameScene).GetField("players", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        var targetPlayer = typeof(GameScene).GetMethod("TargetPlayer", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var remoteState = new PlayerStateData { Id = 42, Username = "target", Transform = new PlayerTransformData { PositionZ = -4 } };
        var remote = new ModForge.Client.Entities.RemotePlayer(scene, remoteState);
        remote.Apply(remoteState, true);
        players.Add(42, remote);
        scene.Camera.Position = new Vector3(0, 1.8f, 0);
        scene.Camera.Rotation = Quaternion.Identity;
        if (targetPlayer.Invoke(scene, [5f]) != remote)
            throw new Exception("Visible player was not targeted");
        var blockingChunk = new Chunk(scene, new ChunkData { X = 0, Y = 0, Z = -1, Size = 16 }.Serialize());
        scene.Add(blockingChunk);
        blockingChunk.Octree.Insert(new BasicBlock(blockingChunk) { Position = new Vector3(0, 2, -2) });
        if (targetPlayer.Invoke(scene, [5f]) != null)
            throw new Exception("Player was targeted through a block");
        scene.Remove(blockingChunk);
        players.Remove(42);
        Client.Disconnect();

        checkedMovement = true;
        Console.WriteLine("Player physics probe passed");
        game.Exit();
    }
}
