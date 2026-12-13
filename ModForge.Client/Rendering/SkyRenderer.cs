using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ModForge.Client.Rendering;

public sealed class SkyRenderer : IDisposable
{
    private const int LatitudeSegments = 48;
    private const int LongitudeSegments = 96;
    private const int DiscSegments = 32;
    private const float SkyRadius = 30f;

    private readonly GraphicsDevice _device;
    private readonly BasicEffect _effect;
    private readonly Vector3[] _directions;
    private readonly VertexPositionColor[] _skyVertices;
    private readonly short[] _skyIndices;
    private readonly VertexPositionColor[] _discVertices = new VertexPositionColor[DiscSegments * 9];
    private bool _disposed;

    public static float Daylight(float timeOfDay)
    {
        float angle = MathHelper.TwoPi * (timeOfDay - 0.25f);
        return MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((MathF.Sin(angle) + 0.15f) / 0.4f, 0f, 1f));
    }

    public SkyRenderer(GraphicsDevice graphicsDevice)
    {
        _device = graphicsDevice ?? throw new ArgumentNullException(nameof(graphicsDevice));
        _effect = new BasicEffect(graphicsDevice)
        {
            VertexColorEnabled = true,
            TextureEnabled = false,
            LightingEnabled = false
        };

        _directions = new Vector3[(LatitudeSegments + 1) * (LongitudeSegments + 1)];
        _skyVertices = new VertexPositionColor[_directions.Length];
        _skyIndices = new short[LatitudeSegments * LongitudeSegments * 6];

        for (int latitude = 0; latitude <= LatitudeSegments; latitude++)
        {
            float angle = -MathHelper.PiOver2 + MathHelper.Pi * latitude / LatitudeSegments;
            float horizontal = MathF.Cos(angle);
            for (int longitude = 0; longitude <= LongitudeSegments; longitude++)
            {
                float azimuth = MathHelper.TwoPi * longitude / LongitudeSegments;
                int index = latitude * (LongitudeSegments + 1) + longitude;
                _directions[index] = new Vector3(horizontal * MathF.Cos(azimuth), MathF.Sin(angle), horizontal * MathF.Sin(azimuth));
            }
        }

        int nextIndex = 0;
        for (int latitude = 0; latitude < LatitudeSegments; latitude++)
        {
            for (int longitude = 0; longitude < LongitudeSegments; longitude++)
            {
                short lower = (short)(latitude * (LongitudeSegments + 1) + longitude);
                short upper = (short)(lower + LongitudeSegments + 1);
                _skyIndices[nextIndex++] = lower;
                _skyIndices[nextIndex++] = upper;
                _skyIndices[nextIndex++] = (short)(lower + 1);
                _skyIndices[nextIndex++] = (short)(lower + 1);
                _skyIndices[nextIndex++] = upper;
                _skyIndices[nextIndex++] = (short)(upper + 1);
            }
        }
    }

    public void Draw(Camera camera, float timeOfDay)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(camera);
        if (!float.IsFinite(timeOfDay))
            throw new ArgumentOutOfRangeException(nameof(timeOfDay));

        float time = timeOfDay - MathF.Floor(timeOfDay);
        float angle = MathHelper.TwoPi * (time - 0.25f);
        Vector3 sunDirection = new(MathF.Cos(angle), MathF.Sin(angle), 0f);
        float daylight = Daylight(time);
        Vector3 zenith = Vector3.Lerp(new Vector3(0.005f, 0.012f, 0.035f), new Vector3(0.16f, 0.42f, 0.8f), daylight);
        Vector3 horizon = Vector3.Lerp(new Vector3(0.015f, 0.025f, 0.06f), new Vector3(0.43f, 0.67f, 0.9f), daylight);

        for (int index = 0; index < _directions.Length; index++)
        {
            Vector3 direction = _directions[index];
            float height = MathHelper.Clamp((direction.Y + 0.13f) / 0.26f, 0f, 1f);
            float horizonFade = MathHelper.SmoothStep(0f, 1f, height);
            Vector3 color = Vector3.Lerp(horizon, zenith, MathHelper.Clamp(direction.Y, 0f, 1f));
            _skyVertices[index] = new VertexPositionColor(direction * SkyRadius, new Color(color * horizonFade));
        }

        Matrix view = camera.View;
        view.M41 = view.M42 = view.M43 = 0f;
        _effect.World = Matrix.Identity;
        _effect.View = view;
        _effect.Projection = camera.Projection;

        BlendState previousBlend = _device.BlendState;
        DepthStencilState previousDepth = _device.DepthStencilState;
        RasterizerState previousRasterizer = _device.RasterizerState;
        try
        {
            _device.BlendState = BlendState.Opaque;
            _device.DepthStencilState = DepthStencilState.None;
            _device.RasterizerState = RasterizerState.CullNone;
            foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, _skyVertices, 0, _skyVertices.Length, _skyIndices, 0, _skyIndices.Length / 3);
            }

            _device.BlendState = BlendState.NonPremultiplied;
            DrawDisc(sunDirection, 0.045f, new Color(255, 242, 190));
            DrawDisc(-sunDirection, 0.035f, new Color(205, 220, 245));
        }
        finally
        {
            _device.BlendState = previousBlend;
            _device.DepthStencilState = previousDepth;
            _device.RasterizerState = previousRasterizer;
        }
    }

    private void DrawDisc(Vector3 direction, float radius, Color color)
    {
        float visibility = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(direction.Y / 0.08f, 0f, 1f));
        if (visibility <= 0f)
            return;

        Vector3 axis = MathF.Abs(direction.Y) > 0.99f ? Vector3.Right : Vector3.Up;
        Vector3 right = Vector3.Normalize(Vector3.Cross(direction, axis));
        Vector3 up = Vector3.Cross(right, direction);
        Vector3 center = direction * (SkyRadius * 0.9f);
        float innerRadius = radius * SkyRadius * 0.9f;
        float outerRadius = innerRadius * 1.15f;
        Color solid = new(color.R, color.G, color.B, (byte)(255f * visibility));
        Color transparent = new(color.R, color.G, color.B, (byte)0);

        for (int segment = 0; segment < DiscSegments; segment++)
        {
            float firstAngle = MathHelper.TwoPi * segment / DiscSegments;
            float secondAngle = MathHelper.TwoPi * (segment + 1) / DiscSegments;
            Vector3 first = right * MathF.Cos(firstAngle) + up * MathF.Sin(firstAngle);
            Vector3 second = right * MathF.Cos(secondAngle) + up * MathF.Sin(secondAngle);
            int index = segment * 9;
            _discVertices[index] = new VertexPositionColor(center, solid);
            _discVertices[index + 1] = new VertexPositionColor(center + first * innerRadius, solid);
            _discVertices[index + 2] = new VertexPositionColor(center + second * innerRadius, solid);
            _discVertices[index + 3] = new VertexPositionColor(center + first * innerRadius, solid);
            _discVertices[index + 4] = new VertexPositionColor(center + first * outerRadius, transparent);
            _discVertices[index + 5] = new VertexPositionColor(center + second * outerRadius, transparent);
            _discVertices[index + 6] = new VertexPositionColor(center + first * innerRadius, solid);
            _discVertices[index + 7] = new VertexPositionColor(center + second * outerRadius, transparent);
            _discVertices[index + 8] = new VertexPositionColor(center + second * innerRadius, solid);
        }

        foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.TriangleList, _discVertices, 0, _discVertices.Length / 3);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _effect.Dispose();
        _disposed = true;
    }
}