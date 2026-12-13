using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.World;
using ModForge.Core.Network;

namespace ModForge.Client.Rendering;

public interface IWeatherEffect : IDisposable
{
    void Update(GameTime gameTime, Camera camera);
    void Draw(Camera camera);
}

public interface IWeatherProvider
{
    void RegisterWeather(WeatherRenderer renderer);
}

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class WeatherEffectAttribute(string id) : Attribute
{
    public string Id { get; } = id;
}

public sealed class WeatherRenderer : GameObject
{
    private readonly Dictionary<string, IWeatherEffect> effects = new(StringComparer.Ordinal);
    private readonly WeatherTracker weather;
    private readonly Camera camera;

    public WeatherRenderer(GameObject parent, Camera camera, WeatherTracker weather) : base(parent)
    {
        this.camera = camera ?? throw new ArgumentNullException(nameof(camera));
        this.weather = weather ?? throw new ArgumentNullException(nameof(weather));
        DrawOrder = 1;
        Register(WeatherData.Rain, new RainWeatherEffect(GraphicsDevice));
    }

    public void Register(string type, IWeatherEffect effect)
    {
        if (!WeatherData.IsValidType(type)) throw new ArgumentException("Invalid weather type.", nameof(type));
        ArgumentNullException.ThrowIfNull(effect);
        effects.Add(type, effect);
    }

    internal bool HasEffect(string type) => type != null && effects.ContainsKey(type);
    internal bool HasEffectType(Type type)
    {
        foreach (var effect in effects.Values)
            if (effect.GetType() == type) return true;
        return false;
    }

    public override void Update(GameTime gameTime)
    {
        if (effects.TryGetValue(weather.Type, out var effect)) effect.Update(gameTime, camera);
    }

    public override void Draw(GameTime gameTime)
    {
        if (effects.TryGetValue(weather.Type, out var effect)) effect.Draw(camera);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var effect in effects.Values) effect.Dispose();
            effects.Clear();
        }
        base.Dispose(disposing);
    }
}

public sealed class RainWeatherEffect : IWeatherEffect
{
    private const int DropCount = 384;
    private readonly GraphicsDevice device;
    private readonly BasicEffect effect;
    private readonly VertexPositionColor[] vertices = new VertexPositionColor[DropCount * 6];
    private double elapsed;
    private bool disposed;

    public RainWeatherEffect(GraphicsDevice graphicsDevice)
    {
        device = graphicsDevice ?? throw new ArgumentNullException(nameof(graphicsDevice));
        effect = new BasicEffect(device) { VertexColorEnabled = true, TextureEnabled = false, LightingEnabled = false };
    }

    public void Update(GameTime gameTime, Camera camera)
    {
        double seconds = gameTime.ElapsedGameTime.TotalSeconds;
        if (double.IsFinite(seconds) && seconds > 0) elapsed = (elapsed + seconds % 20) % 20;
    }

    public void Draw(Camera camera)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Vector3 right = new(camera.View.M11, camera.View.M21, camera.View.M31);
        Vector3 origin = new(MathF.Floor(camera.Position.X / 8) * 8,
            MathF.Floor(camera.Position.Y / 8) * 8, MathF.Floor(camera.Position.Z / 8) * 8);
        Color color = new(165, 200, 225, 125);
        for (int index = 0; index < DropCount; index++)
        {
            float x = Sample(index, 1) * 32 - 12;
            float z = Sample(index, 2) * 32 - 12;
            float phase = (float)((Sample(index, 3) + elapsed * 0.55) % 1);
            Vector3 bottom = origin + new Vector3(x, 20 - phase * 32, z);
            Vector3 width = right * 0.025f;
            Vector3 top = bottom + new Vector3(-0.15f, 0.9f, 0);
            int vertex = index * 6;
            vertices[vertex] = new(bottom - width, color);
            vertices[vertex + 1] = new(top - width, color);
            vertices[vertex + 2] = new(top + width, color);
            vertices[vertex + 3] = new(bottom - width, color);
            vertices[vertex + 4] = new(top + width, color);
            vertices[vertex + 5] = new(bottom + width, color);
        }
        effect.World = Matrix.Identity;
        effect.View = camera.View;
        effect.Projection = camera.Projection;
        BlendState blend = device.BlendState;
        DepthStencilState depth = device.DepthStencilState;
        RasterizerState rasterizer = device.RasterizerState;
        try
        {
            device.BlendState = BlendState.NonPremultiplied;
            device.DepthStencilState = DepthStencilState.DepthRead;
            device.RasterizerState = RasterizerState.CullNone;
            foreach (EffectPass pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, vertices, 0, vertices.Length / 3);
            }
        }
        finally
        {
            device.BlendState = blend;
            device.DepthStencilState = depth;
            device.RasterizerState = rasterizer;
        }
    }

    private static float Sample(int index, uint salt)
    {
        uint value = (uint)index * 747796405u + salt * 2891336453u;
        value = (value ^ (value >> 16)) * 2246822519u;
        value = (value ^ (value >> 13)) * 3266489917u;
        return (value ^ (value >> 16)) / (float)uint.MaxValue;
    }

    public void Dispose()
    {
        if (disposed) return;
        effect.Dispose();
        disposed = true;
    }
}