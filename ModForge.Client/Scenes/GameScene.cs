using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Blocks;

namespace ModForge.Client.Scenes;

public class GameScene<T>(ModForge modForge) : Scene(modForge) where T : WorldGen.WorldGen, new ()
{
    public T WorldGen { get; private set; } = new T();

    public Player Player { get; private set; } = new Player(modForge);

    public Camera Camera { get; private set; } = new Camera(modForge);

    Dictionary<Vector3, List<Block>> LoadedChunks { get; set; } = [];

    int chunkLoadDistance = 1;
    int chunkSize = 16;

    public override void Initialize()
    {
        Player.Initialize();
        Camera.Initialize();

        loadChunks();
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
        foreach(var chunk in LoadedChunks)
        {
            foreach(var block in chunk.Value)
            {
                block.DrawModel(Camera.View, Camera.Projection);
            }
        }
    }

    void loadChunks()
    {
        Vector3 playerChunkPos = Player.GetChunkPosition(chunkSize);

        for(int x = -chunkLoadDistance; x <= chunkLoadDistance; x++)
        {
            for(int y = -chunkLoadDistance; y <= chunkLoadDistance; y++)
            {
                for(int z = -chunkLoadDistance; z <= chunkLoadDistance; z++)
                {
                    Vector3 realPos = new
                    (
                        playerChunkPos.X + x,
                        playerChunkPos.Y + y,
                        playerChunkPos.Z + z
                    );

                    LoadedChunks[realPos] = WorldGen.GetChunkData(modForge, realPos);
                }
            }
        }
    }
}