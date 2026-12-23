using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client;
using ModForge.Client.Blocks;
using ModForge.Client.Rendering;

namespace BaseMod.Client;

public abstract class TorchBase : TexturedBlock<TorchBase>, ICustomChunkBlock, IOrientedBlock, IParticleEmitter
{
    public Type PredictPlacementType(byte face) => face switch
    {
        0 => typeof(TorchWestBlock),
        1 => typeof(TorchEastBlock),
        3 => typeof(TorchBlock),
        4 => typeof(TorchNorthBlock),
        5 => typeof(TorchSouthBlock),
        _ => null
    };
    private float particleAccumulator;
    protected TorchBase(GameObject parent) : base(parent) => SetMaxHealth(1);
    protected virtual Vector3 WallOffset => Vector3.Zero;
    protected virtual Color LightColor => new(255, 202, 135);
    protected virtual float LightRadius => 10f;
    protected virtual float LightIntensity => 1f;
    protected override string TextureName => "torch";
    protected override Color FallbackColor => Color.Orange;
    public override bool IsSolid => false;
    public override bool IsTransparent => true;
    public override bool IsCutout => true;
    public override BoundingBox LocalBounds => new(WallOffset + new Vector3(-0.15f, -0.5f, -0.15f),
        WallOffset + new Vector3(0.15f, 0.25f, 0.15f));
    public override LightSource Light =>
        new TorchLight(WallOffset + new Vector3(0, 0.16f, 0), LightColor, LightRadius, LightIntensity);
    public Vector3 ParticlePosition => Position + WallOffset + new Vector3(0, 0.25f, 0);

    public void EmitParticles(ParticleSystem particles, float elapsedSeconds)
    {
        particleAccumulator = System.Math.Min(particleAccumulator + elapsedSeconds * 14f, 4f);
        while (particleAccumulator >= 1f)
        {
            particleAccumulator--;
            var random = System.Random.Shared;
            var offset = new Vector3((random.NextSingle() - 0.5f) * 0.09f, 0,
                (random.NextSingle() - 0.5f) * 0.09f);
            var velocity = new Vector3((random.NextSingle() - 0.5f) * 0.13f,
                0.25f + random.NextSingle() * 0.25f, (random.NextSingle() - 0.5f) * 0.13f);
            if (!particles.Spawn(new Particle(ParticlePosition + offset, velocity, new Vector3(0, 0.2f, 0),
                    0.35f + random.NextSingle() * 0.3f, 0.11f, 0.02f,
                    new Color(255, 215, 50, 230), new Color(235, 25, 0, 0), particles.FlameTexture))) break;
        }
    }

    public IEnumerable<VertexPositionTexture> GetChunkVertices()
    {
        var offset = WallOffset;
        Vector3 a = offset + new Vector3(-0.24f, -0.5f, -0.24f);
        Vector3 b = offset + new Vector3(0.24f, -0.5f, 0.24f);
        Vector3 c = b + new Vector3(0, 0.75f, 0);
        Vector3 d = a + new Vector3(0, 0.75f, 0);
        foreach (var vertex in Quad(a, b, c, d)) yield return vertex;
        a = offset + new Vector3(-0.24f, -0.5f, 0.24f);
        b = offset + new Vector3(0.24f, -0.5f, -0.24f);
        c = b + new Vector3(0, 0.75f, 0);
        d = a + new Vector3(0, 0.75f, 0);
        foreach (var vertex in Quad(a, b, c, d)) yield return vertex;
    }

    private static IEnumerable<VertexPositionTexture> Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        var vertices = new[] { new VertexPositionTexture(a, new(0, 1)), new VertexPositionTexture(b, new(1, 1)),
            new VertexPositionTexture(c, new(1, 0)), new VertexPositionTexture(d, new(0, 0)) };
        foreach (int i in new[] { 0, 1, 2, 0, 2, 3, 2, 1, 0, 3, 2, 0 }) yield return vertices[i];
    }

    private sealed class TorchLight(Vector3 offset, Color color, float radius, float intensity) : LightSource
    {
        public override Vector3 Offset => offset;
        public override Color Color => color;
        public override float Radius => radius;
        public override float Intensity => intensity;
    }
}

[ChunkBatched]
public sealed class TorchBlock(GameObject parent) : TorchBase(parent);
[ChunkBatched, HiddenBlockItem]
public sealed class TorchWestBlock(GameObject parent) : TorchBase(parent) { protected override Vector3 WallOffset => new(0.32f, 0, 0); }
[ChunkBatched, HiddenBlockItem]
public sealed class TorchEastBlock(GameObject parent) : TorchBase(parent) { protected override Vector3 WallOffset => new(-0.32f, 0, 0); }
[ChunkBatched, HiddenBlockItem]
public sealed class TorchNorthBlock(GameObject parent) : TorchBase(parent) { protected override Vector3 WallOffset => new(0, 0, 0.32f); }
[ChunkBatched, HiddenBlockItem]
public sealed class TorchSouthBlock(GameObject parent) : TorchBase(parent) { protected override Vector3 WallOffset => new(0, 0, -0.32f); }
