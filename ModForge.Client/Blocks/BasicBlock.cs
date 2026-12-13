using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Scenes;

namespace ModForge.Client.Blocks;

[ChunkBatched]
public class BasicBlock(GameObject parent) : Block(parent), IChunkBatchedBlock
{
    static Texture2D texture;

    public Texture2D GetChunkTexture() => texture ??= Game.Content.Load<Texture2D>("blocks/stone");

    public override void Draw(GameTime gameTime)
    {
        Effect.Texture = GetChunkTexture();
        base.Draw(gameTime);
    }
}