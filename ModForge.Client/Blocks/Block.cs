using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Rendering;
using ModForge.Client.Scenes;
using ModForge.Core;

namespace ModForge.Client.Blocks;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ChunkBatchedAttribute : Attribute;

public interface IChunkBatchedBlock
{
    Texture2D GetChunkTexture();
}

public abstract class Block : Object3D
{
    public BoundingBox BoundingBox { get; private set; }
    public Stat<int> Health => Stats.Get<int>("Health");

    static BlockModelRenderer renderer;

    

    protected static BasicEffect Effect;

    public Block(GameObject parent) : base(parent)
    {
        Stats.Add("Health", 20);
        PositionChanged += (s, e) => updateBoundingBox();
        updateBoundingBox();
    }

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
        Effect.View = Game.Scene.Camera.View;
        Effect.Projection = Game.Scene.Camera.Projection;
        Effect.DiffuseColor = Game.Scene is GameScene scene ? new Vector3(scene.WorldLight) : Vector3.One;

        renderer.Draw(Effect);
    }

    void updateBoundingBox() => BoundingBox = new BoundingBox(
        Position - Vector3.One * 0.5f,
        Position + Vector3.One * 0.5f
    );
}