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
    private readonly Effect effect;
    private readonly BoundingFrustum lightFrustum = new(Matrix.Identity);
    private ShadowQualityLevel allocatedQuality = ShadowQualityLevel.High;
    public bool Active { get; private set; }

    public SunShadowRenderer(GraphicsDevice device)
    {
        this.device = device;
        using Stream stream = typeof(SunShadowRenderer).Assembly.GetManifestResourceStream("ModForge.Client.SunShadows.mgfxo")
            ?? throw new InvalidOperationException("Missing sun shadow effect");
        using var data = new MemoryStream();
        stream.CopyTo(data);
        effect = new Effect(device, data.ToArray());
        map = CreateMap(allocatedQuality);
    }

    public void Render(IEnumerable<Chunk> chunks, Camera camera, float timeOfDay, GameTime gameTime)
    {
        var quality = GameSettings.Current.ShadowQuality;
        Active = quality != ShadowQualityLevel.None;
        if (!Active) return;
        if (quality != allocatedQuality)
        {
            map.Dispose();
            map = CreateMap(quality);
            allocatedQuality = quality;
        }

        Vector3 sun = SkyRenderer.SunDirection(timeOfDay);
        Active = sun.Y > 0.03f;
        if (!Active) return;

        Vector3 up = Vector3.Backward;
        Vector3 right = Vector3.Normalize(Vector3.Cross(up, sun));
        Vector3 lightUp = Vector3.Cross(sun, right);
        var (resolution, extent) = QualitySettings(quality);
        float texelSize = 2f * extent / resolution;
        static float Snap(float coordinate, float step) => MathF.Round(coordinate / step) * step;
        // Keep the shadow-map texel grid fixed in light space as the camera moves.
        Vector3 center = right * Snap(Vector3.Dot(camera.Position, right), texelSize) +
            lightUp * Snap(Vector3.Dot(camera.Position, lightUp), texelSize) +
            sun * Vector3.Dot(camera.Position, sun);
        Matrix view = Matrix.CreateLookAt(center + sun * 100f, center, up);
        Matrix light = view * Matrix.CreateOrthographic(extent * 2, extent * 2, 1f, 200f);
        lightFrustum.Matrix = light;
        effect.Parameters["LightViewProjection"].SetValue(light);
        effect.Parameters["ViewProjection"].SetValue(camera.View * camera.Projection);
        effect.Parameters["WorldLight"].SetValue(MathHelper.Lerp(0.18f, 1f, SkyRenderer.Daylight(timeOfDay)));
        effect.Parameters["ShadowStrength"].SetValue(0.55f * MathHelper.Clamp((sun.Y - 0.03f) / 0.15f, 0f, 1f));
        effect.Parameters["ShadowTexelSize"].SetValue(1f / resolution);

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
        effect.Dispose();
    }
}
