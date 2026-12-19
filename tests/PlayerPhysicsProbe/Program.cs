using System;
using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;
using ModForge.Client.World;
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
        foreach (byte y in new byte[] { 1, 2, 3 })
        {
            var block = new BasicBlock(chunk) { Position = new Vector3(0, y, 0) };
            chunk.Octree.Insert(block);
        }

        scene.Player.Position = new Vector3(0, 0.6f, 2);
        scene.Player.Physics.MoveHorizontal(new Vector3(0, 0, -3));
        if (scene.Player.Position.Z is <= 0.7f or >= 0.9f)
            throw new Exception($"Player tunneled through the wall or stopped too early: Z={scene.Player.Position.Z}");

        checkedMovement = true;
        Console.WriteLine("Player physics probe passed");
        game.Exit();
    }
}
