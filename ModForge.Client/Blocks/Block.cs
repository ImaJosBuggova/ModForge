using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Rendering;
using ModForge.Client.Scenes;
using ModForge.Core;

namespace ModForge.Client.Blocks;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ChunkBatchedAttribute : Attribute;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class HiddenBlockItemAttribute : Attribute;

public interface IChunkBatchedBlock
{
    Texture2D GetChunkTexture();
    Texture2D GetChunkTexture(int face) => GetChunkTexture();
}

public interface IAnimatedChunkBatchedBlock
{
    void UpdateChunkTexture(Texture2D texture, GameTime gameTime);
}

public interface ICrossedPlantBlock;

public abstract class LightSource
{
    public virtual Vector3 Offset => Vector3.Zero;
    public virtual Color Color => Color.White;
    public virtual float Radius => 8f;
    public virtual float Intensity => 1f;
}

public interface ICustomChunkBlock
{
    IEnumerable<VertexPositionTexture> GetChunkVertices();
}

public interface IOrientedBlock
{
    /// <summary>Returns the locally predicted placement type, or null to wait for the server.</summary>
    Type PredictPlacementType(byte face) => null;
}

public interface IFluidBlock
{
    string FluidId { get; }
    int FlowLevel { get; }
    int MaxFlowLevel { get; }
    Type FlowBlockType(int level);
}

public abstract class Block : Object3D
{
    public BoundingBox BoundingBox { get; private set; }
    public virtual bool IsSolid => true;
    public virtual bool IsTransparent => false;
    public virtual bool IsFluid => false;
    public virtual bool IsCutout => false;
    public virtual Color ChunkTint => Color.White;
    public virtual LightSource Light => null;
    public virtual void EmitBreakParticles(ParticleSystem particles) => particles.EmitBlockDebris(this);
    public virtual BoundingBox LocalBounds => new(-Vector3.One * 0.5f, Vector3.One * 0.5f);
    public Stat<int> Health => Stats.Get<int>("Health");
    public int MaxHealth { get; private set; } = 20;
    // Blocks that are currently below full health, used to draw crack overlays.
    public static readonly HashSet<Block> Damaged = [];

    static BlockModelRenderer renderer;

    

    protected static BasicEffect Effect;

    public Block(GameObject parent) : base(parent)
    {
        Stats.Add("Health", 20);
        Health.StatChanged += (s, e) =>
        {
            MaxHealth = Math.Max(MaxHealth, Health.Value);
            if (Health.Value < MaxHealth) Damaged.Add(this);
            else Damaged.Remove(this);
        };
        PositionChanged += (s, e) => updateBoundingBox();
        updateBoundingBox();
    }

    protected void SetMaxHealth(int value)
    {
        if (value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
        MaxHealth = value;
        Health.Value = value;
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

    protected override void Dispose(bool disposing)
    {
        if (disposing) Damaged.Remove(this);
        base.Dispose(disposing);
    }

    void updateBoundingBox() => BoundingBox = new BoundingBox(Position + LocalBounds.Min, Position + LocalBounds.Max);
}