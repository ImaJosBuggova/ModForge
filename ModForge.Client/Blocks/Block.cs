using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.BaseTypes;
using ModForge.Client.Rendering;

namespace ModForge.Client.Blocks;

public abstract class Block(ModForge modForge) : Object3D(modForge)
{
    static BlockModelRenderer renderer;
    protected static BasicEffect Effect;

    //public ModelRenderer Renderer;
    //public BasicEffect Effect;

    protected override void LoadContent()
    {
        renderer ??= new BlockModelRenderer(GraphicsDevice);
        Effect ??= new BasicEffect(GraphicsDevice)
        {
            TextureEnabled = true,
            LightingEnabled = false
        };
    }

    public virtual void DrawModel(Matrix view, Matrix projection)
    {
        Effect.World = World;
        Effect.View = view;
        Effect.Projection = projection;

        renderer.Draw(Effect);
    }
}