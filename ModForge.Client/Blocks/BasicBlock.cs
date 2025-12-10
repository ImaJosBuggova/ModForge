using System.Linq.Expressions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Rendering;

namespace ModForge.Client.Blocks;

public class BasicBlock(ModForge modForge) : Block(modForge)
{
    static Texture2D texture;

    public override void DrawModel(Matrix view, Matrix projection)
    {
        Effect.Texture = texture ??= modForge.Content.Load<Texture2D>("blocks/stone");
        base.DrawModel(view, projection);
    }
}