using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Blocks;
using ModForge.Client.World;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Client.Scenes;

public class GameScene(ModForge modForge) : Scene(modForge)
{
    public Player Player { get; private set; }

    public InputManager InputManager { get; private set; } = new InputManager(modForge);
    //public Camera Camera { get; private set; } = new Camera(modForge);

    // public List<Block> Blocks { get; private set; } = [];

    // ConcurrentQueue<Block> blockLoadQueue = new();

    public override void Initialize()
    {
        base.Initialize();

        Player = new Player(this);
        Player.Initialize();
        //Camera.Initialize();

        Client.OnServerMessage += msg =>
        {
            if(msg.Key == 0) Console.WriteLine($"[Server] {System.Text.Encoding.UTF8.GetString(msg.Value)}");
            else if(msg.Key == 1) Add(new Chunk(this, msg.Value));
        };

        var chunkRange = 1;
        for(int x = -chunkRange; x <= chunkRange; x++)
        for(int y = -chunkRange; y <= chunkRange; y++)
        for(int z = -chunkRange; z <= chunkRange; z++)
            Client.Stream.SendPacket(new (1, new ChunkRequestData
            {
                X = (byte)(x + 128),
                Y = (byte)(y + 128),
                Z = (byte)(z + 128)
            }.Serialize()));

        Game.IsMouseVisible = false;
        Game.LockMouse = true;
    }

    protected override void LoadContent()
    {
        base.LoadContent();
    }

    // public override void Update(GameTime gameTime)
    // {
        

    //     //Mouse.SetPosition(center.X, center.Y);
    // }
}