using System;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Blocks;

namespace ModForge.Client.Scenes;

public class GameScene(ModForge modForge, Client client) : Scene(modForge)
{
    public Player Player { get; private set; } = new Player(modForge);

    public Camera Camera { get; private set; } = new Camera(modForge);

    public List<Block> Blocks { get; private set; } = [];

    public override void Initialize()
    {
        Player.Initialize();
        Camera.Initialize();

        client.ServerCommands.Add("SetBlocks", (c, msg) =>
        {
            foreach(var svrBlock in JsonSerializer.Deserialize<(int PosX, int PosY, int PosZ, string Type)[]>(msg))
            {
                var block = (Block)Activator.CreateInstance(Type.GetType(svrBlock.Type), modForge);
                block.Initialize();
                Blocks.Add(block);
            }
            
        });

        client.Start();

        
    }

    public override void Update(GameTime gameTime)
    {
        var mouse = Mouse.GetState();
        var center = new Point(
            GraphicsDevice.Viewport.Width / 2,
            GraphicsDevice.Viewport.Height / 2
        );

        // Calculate delta BEFORE resetting mouse
        int dx = mouse.X - center.X;
        int dy = mouse.Y - center.Y;

        // Send mouse movement to the player
        Camera.ApplyMouseDelta(dx, dy);

        // Re-center mouse
        Mouse.SetPosition(center.X, center.Y);

        // Normal update (movement, view matrix)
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