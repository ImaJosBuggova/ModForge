using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Scenes;

namespace ModForge.Client.Blocks;

public class BasicBlock(GameObject parent) : Block(parent)
{
    static Texture2D texture;

    public override void Draw(GameTime gameTime)
    {
        Effect.Texture = texture ??= Game.Content.Load<Texture2D>("blocks/stone");
        base.Draw(gameTime);
    }
}