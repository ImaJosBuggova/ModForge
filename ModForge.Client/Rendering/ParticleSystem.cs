using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;
using ModForge.Client.World;

namespace ModForge.Client.Rendering;

public readonly record struct Particle(
    Vector3 Position, Vector3 Velocity, Vector3 Acceleration, float Lifetime,
    float StartSize, float EndSize, Color StartColor, Color EndColor,
    Texture2D Texture = null, Rectangle? Source = null);

public interface IParticleEmitter
{
    Vector3 ParticlePosition { get; }
    void EmitParticles(ParticleSystem particles, float elapsedSeconds);
}

public sealed class ParticleSystem(GameScene scene) : GameObject(scene)
{
    public const int Capacity = 16384;
    private const float EmitterDistance = 48f;
    private struct ActiveParticle
    {
        public Particle Definition;
        public Vector3 Position;
        public Vector3 Velocity;
        public float Age;
    }

    private readonly ActiveParticle[] particles = new ActiveParticle[Capacity];
    private readonly HashSet<IParticleEmitter> emitters = new();
    private readonly Dictionary<Texture2D, List<int>> batches = new();
    private readonly VertexPositionColorTexture[] vertices = new VertexPositionColorTexture[Capacity * 6];
    private int count;
    private BasicEffect effect;
    private Texture2D white;
    private Texture2D flame;

    public int ParticleCount => count;
    public Texture2D FlameTexture => flame ?? throw new InvalidOperationException("Particle system has not been initialized.");

    protected override void LoadContent()
    {
        effect = new BasicEffect(GraphicsDevice) { TextureEnabled = true, VertexColorEnabled = true, LightingEnabled = false };
        white = new Texture2D(GraphicsDevice, 1, 1);
        white.SetData([Color.White]);
        const int size = 16;
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x + 0.5f - size / 2f) / (size / 2f);
            float dy = (y + 0.5f - size / 2f) / (size / 2f);
            byte alpha = (byte)(255 * MathHelper.Clamp((1f - MathF.Sqrt(dx * dx + dy * dy)) * 2f, 0, 1));
            pixels[y * size + x] = new Color(255, 255, 255, (int)alpha);
        }
        flame = new Texture2D(GraphicsDevice, size, size);
        flame.SetData(pixels);
    }

    public bool Spawn(Particle particle)
    {
        static bool Finite(Vector3 vector) =>
            float.IsFinite(vector.X) && float.IsFinite(vector.Y) && float.IsFinite(vector.Z);
        if (!Finite(particle.Position) || !Finite(particle.Velocity) || !Finite(particle.Acceleration) ||
            !float.IsFinite(particle.Lifetime) || particle.Lifetime <= 0 ||
            !float.IsFinite(particle.StartSize) || particle.StartSize <= 0 ||
            !float.IsFinite(particle.EndSize) || particle.EndSize < 0 ||
            particle.Texture?.IsDisposed == true ||
            (particle.Source is { } source && (particle.Texture == null || source.X < 0 || source.Y < 0 ||
                source.Width <= 0 || source.Height <= 0 || source.Right > particle.Texture.Width || source.Bottom > particle.Texture.Height)))
            throw new ArgumentException("Invalid particle parameters.", nameof(particle));
        if (count == Capacity) return false;
        particles[count++] = new ActiveParticle { Definition = particle, Position = particle.Position, Velocity = particle.Velocity };
        return true;
    }

    public void EmitBlockDebris(Block block, int quantity = 24)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (quantity < 0 || quantity > Capacity) throw new ArgumentOutOfRangeException(nameof(quantity));
        if (block is not IChunkBatchedBlock textured) return;
        var texture = textured.GetChunkTexture();
        int width = Math.Max(1, texture.Width / 4), height = Math.Max(1, texture.Height / 4);
        var random = Random.Shared;
        for (int i = 0; i < quantity; i++)
        {
            var offset = new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f,
                random.NextSingle() - 0.5f) * 0.7f;
            var velocity = offset * 3f + new Vector3(0, 1.4f + random.NextSingle(), 0);
            var source = new Rectangle(random.Next(texture.Width - width + 1),
                random.Next(texture.Height - height + 1), width, height);
            if (!Spawn(new Particle(block.Position + offset, velocity, new Vector3(0, -9f, 0),
                    0.5f + random.NextSingle() * 0.4f, 0.10f, 0.035f,
                    block.ChunkTint, Color.Transparent, texture, source))) break;
        }
    }

    public void AddEmitter(IParticleEmitter emitter)
    {
        ArgumentNullException.ThrowIfNull(emitter);
        emitters.Add(emitter);
    }

    public void RemoveEmitter(IParticleEmitter emitter) => emitters.Remove(emitter);

    public override void Update(GameTime gameTime)
    {
        if (!ReferenceEquals(Game.Scene, scene) || scene.IsPaused) return;
        float delta = (float)gameTime.ElapsedGameTime.TotalSeconds;
        if (!float.IsFinite(delta) || delta <= 0) return;
        for (int i = count - 1; i >= 0; i--)
        {
            ref var particle = ref particles[i];
            particle.Age += delta;
            if (particle.Age >= particle.Definition.Lifetime || particle.Definition.Texture?.IsDisposed == true)
            {
                particles[i] = particles[--count];
                particles[count] = default;
                continue;
            }
            particle.Position += particle.Velocity * delta + particle.Definition.Acceleration * (0.5f * delta * delta);
            particle.Velocity += particle.Definition.Acceleration * delta;
        }
        foreach (var emitter in emitters)
            if (scene.IsWithinUpdateDistance(emitter.ParticlePosition) &&
                (emitter is not Block { Parent: Chunk chunk } || chunk.LocallyUpdating) &&
                Vector3.DistanceSquared(emitter.ParticlePosition, scene.Camera.Position) <= EmitterDistance * EmitterDistance)
                emitter.EmitParticles(this, delta);
    }

    public override void Draw(GameTime gameTime)
    {
        if (!ReferenceEquals(Game.Scene, scene) || count == 0) return;
        foreach (var texture in batches.Keys)
            if (texture.IsDisposed) batches.Remove(texture);
        foreach (var batch in batches.Values) batch.Clear();
        for (int i = 0; i < count; i++)
        {
            var texture = particles[i].Definition.Texture ?? white;
            if (texture.IsDisposed) continue;
            if (!batches.TryGetValue(texture, out var batch)) batches[texture] = batch = new List<int>();
            batch.Add(i);
        }
        var view = scene.Camera.View;
        var right = new Vector3(view.M11, view.M21, view.M31);
        var up = new Vector3(view.M12, view.M22, view.M32);
        effect.World = Matrix.Identity;
        effect.View = view;
        effect.Projection = scene.Camera.Projection;
        var depth = GraphicsDevice.DepthStencilState;
        var blend = GraphicsDevice.BlendState;
        var rasterizer = GraphicsDevice.RasterizerState;
        var sampler = GraphicsDevice.SamplerStates[0];
        try
        {
            GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
            GraphicsDevice.BlendState = BlendState.NonPremultiplied;
            GraphicsDevice.RasterizerState = RasterizerState.CullNone;
            GraphicsDevice.SamplerStates[0] = SamplerState.PointClamp;
            foreach (var (texture, batch) in batches)
            {
                if (batch.Count == 0) continue;
                int vertex = 0;
                foreach (int i in batch)
                {
                    ref var particle = ref particles[i];
                    float progress = particle.Age / particle.Definition.Lifetime;
                    float half = MathHelper.Lerp(particle.Definition.StartSize, particle.Definition.EndSize, progress) * 0.5f;
                    var color = Color.Lerp(particle.Definition.StartColor, particle.Definition.EndColor, progress);
                    var area = particle.Definition.Source ?? new Rectangle(0, 0, texture.Width, texture.Height);
                    float u0 = (float)area.Left / texture.Width, u1 = (float)area.Right / texture.Width;
                    float v0 = (float)area.Top / texture.Height, v1 = (float)area.Bottom / texture.Height;
                    var r = right * half;
                    var u = up * half;
                    var p = particle.Position;
                    var a = new VertexPositionColorTexture(p - r - u, color, new(u0, v1));
                    var b = new VertexPositionColorTexture(p + r - u, color, new(u1, v1));
                    var c = new VertexPositionColorTexture(p + r + u, color, new(u1, v0));
                    var d = new VertexPositionColorTexture(p - r + u, color, new(u0, v0));
                    vertices[vertex++] = a; vertices[vertex++] = b; vertices[vertex++] = c;
                    vertices[vertex++] = a; vertices[vertex++] = c; vertices[vertex++] = d;
                }
                effect.Texture = texture;
                foreach (var pass in effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleList, vertices, 0, vertex / 3);
                }
            }
        }
        finally
        {
            GraphicsDevice.DepthStencilState = depth;
            GraphicsDevice.BlendState = blend;
            GraphicsDevice.RasterizerState = rasterizer;
            GraphicsDevice.SamplerStates[0] = sampler;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            emitters.Clear();
            batches.Clear();
            Array.Clear(particles);
            count = 0;
            effect?.Dispose();
            white?.Dispose();
            flame?.Dispose();
        }
        base.Dispose(disposing);
    }
}
