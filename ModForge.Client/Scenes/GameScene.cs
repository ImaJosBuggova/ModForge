using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Blocks;

namespace ModForge.Client.Scenes;

public class GameScene(ModForge modForge, Client client) : Scene(modForge)
{
    public Player Player { get; private set; } = new Player(modForge);

    public Camera Camera { get; private set; } = new Camera(modForge);

    public List<Block> Blocks { get; private set; } = [];

    ConcurrentQueue<Block> blockLoadQueue = new();

    public override void Initialize()
    {

        Player.Initialize();
        Camera.Initialize();

        client.OnServerMessage += msg =>
        {
            if(msg.StartsWith("BLOCKDATA "))
            {
                int tally = 0;

                Console.WriteLine("Block loading started");

                var typeCache = new Dictionary<string, Type>();

                foreach(var svrBlock in JsonSerializer.Deserialize<BlockData[]>(msg["BLOCKDATA ".Length..]))
                {
                    Type t;
                    if(typeCache.TryGetValue(svrBlock.T, out Type value)) t = value;
                    else
                    {
                        t = Type.GetType(svrBlock.T);
                        typeCache.Add(svrBlock.T, t);
                    }

                    var block = (Block)Activator.CreateInstance(t, modForge);
                    block.Position = new Vector3(svrBlock.X, svrBlock.Y, svrBlock.Z);
                    block.Initialize();

                    blockLoadQueue.Enqueue(block);

                    tally++;
                }

                Console.WriteLine("Added " + tally + " blocks");
            }
        };

        client.Send("GETBLOCKS");
    }

    protected override void LoadContent()
    {
        base.LoadContent();
    }

    public override void Update(GameTime gameTime)
    {
        while (blockLoadQueue.TryDequeue(out var data))
        {
            Blocks.Add(data);
        }

        var mouse = Mouse.GetState();
        var center = new Point(
            GraphicsDevice.Viewport.Width / 2,
            GraphicsDevice.Viewport.Height / 2
        );

        Camera.ApplyMouseDelta(mouse.X - center.X, mouse.Y - center.Y);

        Mouse.SetPosition(center.X, center.Y);

        Camera.Update(gameTime);
    }

    public override void Draw(GameTime gameTime)
    {
        base.Draw(gameTime);

        foreach(var block in Blocks)
        {
            block.DrawModel(Camera.View, Camera.Projection);
        }
    }
}

public class BlockData
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public string T { get; set; } = "";
}