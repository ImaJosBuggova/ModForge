using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Rendering;
using ModForge.Client.Scenes;

namespace ModForge.Client.Blocks;

public abstract class Block(GameScene scene) : Object3D(scene)
{
    static BlockModelRenderer renderer;
    protected static BasicEffect Effect;

    protected override void LoadContent()
    {
        renderer ??= new BlockModelRenderer(GraphicsDevice);
        Effect ??= new BasicEffect(GraphicsDevice)
        {
            TextureEnabled = true,
            LightingEnabled = false
        };
    }

    public override void Draw(GameTime gameTime)
    {
        Effect.World = World;
        Effect.View = scene.Camera.View;
        Effect.Projection = scene.Camera.Projection;

        renderer.Draw(Effect);
    }
}