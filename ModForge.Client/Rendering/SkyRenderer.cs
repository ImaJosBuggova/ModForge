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
    private const int StarCount = 240;

    private readonly GraphicsDevice _device;
    private readonly BasicEffect _effect;
    private readonly Vector3[] _directions;
    private readonly VertexPositionColor[] _skyVertices;
    private readonly short[] _skyIndices;
    private readonly VertexPositionColor[] _discVertices = new VertexPositionColor[DiscSegments * 9];
    private readonly Vector3[] _stars = new Vector3[StarCount];
    private readonly float[] _starSizes = new float[StarCount];
    private readonly VertexPositionColor[] _starVertices = new VertexPositionColor[StarCount * 6];
    private bool _disposed;

    public static float Daylight(float timeOfDay)
    {
        float angle = MathHelper.TwoPi * (timeOfDay - 0.25f);
        return MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((MathF.Sin(angle) + 0.15f) / 0.4f, 0f, 1f));
    }

    public static Vector3 SunDirection(float timeOfDay)
    {
        float angle = MathHelper.TwoPi * (timeOfDay - 0.25f);
        return new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0f);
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
        var random = new Random(73491);
        for (int i = 0; i < StarCount; i++)
        {
            float y = (float)(random.NextDouble() * 2 - 1);
            float azimuth = (float)(random.NextDouble() * MathHelper.TwoPi);
            float horizontal = MathF.Sqrt(1 - y * y);
            _stars[i] = new Vector3(horizontal * MathF.Cos(azimuth), y, horizontal * MathF.Sin(azimuth));
            _starSizes[i] = 0.012f + (float)random.NextDouble() * 0.016f;
        }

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
        Vector3 sunDirection = SunDirection(time);
        float daylight = Daylight(time);
        Vector3 zenith = Vector3.Lerp(new Vector3(0.008f, 0.014f, 0.035f), new Vector3(0.27f, 0.49f, 0.72f), daylight);
        Vector3 horizon = Vector3.Lerp(new Vector3(0.025f, 0.035f, 0.065f), new Vector3(0.68f, 0.78f, 0.84f), daylight);

        for (int index = 0; index < _directions.Length; index++)
        {
            Vector3 direction = _directions[index];
            Vector3 color = Vector3.Lerp(horizon, zenith, MathHelper.Clamp(direction.Y, 0f, 1f));
            _skyVertices[index] = new VertexPositionColor(direction * SkyRadius, new Color(color));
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
            DrawStars(angle, daylight);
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

    private void DrawStars(float angle, float daylight)
    {
        float darkness = 1f - MathHelper.SmoothStep(0f, 1f, daylight);
        if (darkness <= 0f) return;
        Matrix rotation = Matrix.CreateRotationZ(angle);
        int count = 0;
        for (int i = 0; i < _stars.Length; i++)
        {
            Vector3 direction = Vector3.TransformNormal(_stars[i], rotation);
            float alpha = darkness * MathHelper.SmoothStep(0, 1, MathHelper.Clamp(direction.Y / 0.12f, 0, 1));
            if (alpha <= 0) continue;
            Vector3 axis = MathF.Abs(direction.Y) > 0.99f ? Vector3.Right : Vector3.Up;
            Vector3 right = Vector3.Normalize(Vector3.Cross(direction, axis)) * _starSizes[i];
            Vector3 up = Vector3.Normalize(Vector3.Cross(right, direction)) * _starSizes[i];
            Vector3 center = direction * (SkyRadius * 0.92f);
            Color color = new(224, 232, 255, (int)(alpha * 230));
            var a = new VertexPositionColor(center - right - up, color);
            var b = new VertexPositionColor(center + right - up, color);
            var c = new VertexPositionColor(center + right + up, color);
            var d = new VertexPositionColor(center - right + up, color);
            _starVertices[count++] = a; _starVertices[count++] = b; _starVertices[count++] = c;
            _starVertices[count++] = a; _starVertices[count++] = c; _starVertices[count++] = d;
        }
        if (count == 0) return;
        foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.TriangleList, _starVertices, 0, count / 3);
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