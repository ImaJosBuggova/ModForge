using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.World;

namespace ModForge.Client.Rendering;

internal sealed class SunShadowRenderer : IDisposable
{
    private readonly GraphicsDevice device;
    private RenderTarget2D map;
    private readonly Texture2D unshadowed;
    private readonly Effect effect;
    private readonly BoundingFrustum lightFrustum = new(Matrix.Identity);
    private ShadowQualityLevel allocatedQuality = ShadowQualityLevel.High;
    private Vector3 anchor;
    private bool hasAnchor;
    public bool Active { get; private set; }
    public bool ColorEffectAvailable { get; private set; }
    public Action<Effect, GameTime> DrawExtra { get; set; }

    public SunShadowRenderer(GraphicsDevice device)
    {
        this.device = device;
        using Stream stream = typeof(SunShadowRenderer).Assembly.GetManifestResourceStream("ModForge.Client.SunShadows.mgfxo")
            ?? throw new InvalidOperationException("Missing sun shadow effect");
        using var data = new MemoryStream();
        stream.CopyTo(data);
        effect = new Effect(device, data.ToArray());
        effect.Parameters["WorldLight"].SetValue(1f);
        map = CreateMap(allocatedQuality);
        unshadowed = new Texture2D(device, 1, 1);
        unshadowed.SetData([Color.White]);
    }

    public void SetWorldLight(float worldLight) => effect.Parameters["WorldLight"].SetValue(worldLight);

    public void Render(IEnumerable<Chunk> chunks, Camera camera, float timeOfDay, GameTime gameTime)
    {
        var quality = GameSettings.Current.ShadowQuality;
        if (quality != ShadowQualityLevel.None && quality != allocatedQuality)
        {
            map.Dispose();
            map = CreateMap(quality);
            allocatedQuality = quality;
        }

        Vector3 sun = SkyRenderer.SunDirection(timeOfDay);
        ColorEffectAvailable = sun.Y > 0.03f;
        Active = ColorEffectAvailable && quality != ShadowQualityLevel.None;
        Vector3 up = Vector3.Backward;
        Vector3 right = Vector3.Normalize(Vector3.Cross(up, sun));
        Vector3 lightUp = Vector3.Cross(sun, right);
        var (resolution, extent) = QualitySettings(allocatedQuality);
        float texelSize = 2f * extent / resolution;
        static float Snap(float coordinate, float step) => MathF.Round(coordinate / step) * step;
        // Keep the projection fixed while walking locally, and retain coverage when moving farther.
        if (!hasAnchor || Vector3.DistanceSquared(camera.Position, anchor) > 64f)
        {
            anchor = camera.Position;
            hasAnchor = true;
        }
        Vector3 center = right * Snap(Vector3.Dot(anchor, right), texelSize) +
            lightUp * Snap(Vector3.Dot(anchor, lightUp), texelSize) +
            sun * Snap(Vector3.Dot(anchor, sun), texelSize);
        Matrix view = Matrix.CreateLookAt(center + sun * 100f, center, up);
        Matrix light = view * Matrix.CreateOrthographic(extent * 2, extent * 2, 1f, 200f);
        lightFrustum.Matrix = light;
        effect.Parameters["LightViewProjection"].SetValue(light);
        effect.Parameters["ViewProjection"].SetValue(camera.View * camera.Projection);
        effect.Parameters["CameraPosition"].SetValue(camera.Position);
        float sunlight = MathHelper.Clamp((sun.Y - 0.03f) / 0.15f, 0f, 1f);
        effect.Parameters["SunStrength"].SetValue(sunlight);
        effect.Parameters["ShadowStrength"].SetValue(Active ? 0.55f * sunlight : 0f);
        effect.Parameters["ShadowTexelSize"].SetValue(1f / resolution);
        if (!Active)
        {
            effect.Parameters["ShadowMap"].SetValue(unshadowed);
            return;
        }

        var oldTargets = device.GetRenderTargets();
        var oldViewport = device.Viewport;
        var oldBlend = device.BlendState;
        var oldDepth = device.DepthStencilState;
        var oldRasterizer = device.RasterizerState;
        try
        {
            device.SetRenderTarget(map);
            device.Clear(Color.White);
            device.BlendState = BlendState.Opaque;
            device.DepthStencilState = DepthStencilState.Default;
            device.RasterizerState = RasterizerState.CullNone;
            effect.CurrentTechnique = effect.Techniques["ShadowDepth"];
            foreach (var chunk in chunks)
            {
                var bounds = chunk.Octree.Bounds;
                bounds.Min -= new Vector3(0.5f);
                bounds.Max += new Vector3(0.5f);
                if (lightFrustum.Contains(bounds) != ContainmentType.Disjoint)
                    chunk.DrawShadow(effect, gameTime);
            }
            DrawExtra?.Invoke(effect, gameTime);
        }
        finally
        {
            device.SetRenderTargets(oldTargets);
            device.Viewport = oldViewport;
            device.BlendState = oldBlend;
            device.DepthStencilState = oldDepth;
            device.RasterizerState = oldRasterizer;
        }
        effect.Parameters["ShadowMap"].SetValue(map);
    }

    public Effect ColorEffect()
    {
        effect.CurrentTechnique = effect.Techniques["ShadowColor"];
        return effect;
    }

    private RenderTarget2D CreateMap(ShadowQualityLevel quality)
    {
        int resolution = QualitySettings(quality).resolution;
        return new RenderTarget2D(device, resolution, resolution, false, SurfaceFormat.Color, DepthFormat.Depth24);
    }

    private static (int resolution, float extent) QualitySettings(ShadowQualityLevel quality) =>
        quality switch
        {
            ShadowQualityLevel.Low => (1024, 64f),
            ShadowQualityLevel.Medium => (1536, 72f),
            ShadowQualityLevel.High => (2048, 80f),
            _ => (0, 0f)
        };

    public void Dispose()
    {
        map.Dispose();
        unshadowed.Dispose();
        effect.Dispose();
    }
}
