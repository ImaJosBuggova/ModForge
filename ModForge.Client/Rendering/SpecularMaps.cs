using System;
using System.IO;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ModForge.Client.Rendering;

/// <summary>Pairs albedo textures with RGB roughness, metallic and reflectivity maps.</summary>
public static class SpecularMaps
{
    private static readonly ConditionalWeakTable<Texture2D, Texture2D> maps = new();

    public static string PathFor(string texturePath) => Path.Combine(Path.GetDirectoryName(texturePath) ?? "",
        Path.GetFileNameWithoutExtension(texturePath) + "_s.png");

    public static Texture2D Load(Texture2D texture, string texturePath, int qualityDivisor = 1)
    {
        ArgumentNullException.ThrowIfNull(texture);
        ArgumentOutOfRangeException.ThrowIfLessThan(qualityDivisor, 1);
        string path = PathFor(texturePath);
        if (!File.Exists(path)) return null;

        Texture2D map;
        using (var stream = File.OpenRead(path))
            map = Texture2D.FromStream(texture.GraphicsDevice, stream);
        int width = Math.Min(Math.Max(1, map.Width / qualityDivisor), texture.Width);
        int height = Math.Min(Math.Max(1, map.Height / qualityDivisor), texture.Height);
        if (width != map.Width || height != map.Height)
        {
            var source = new Color[map.Width * map.Height];
            map.GetData(source);
            var scaled = new Color[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                Vector3 sum = Vector3.Zero;
                int count = 0;
                for (int sy = y * map.Height / height; sy < (y + 1) * map.Height / height; sy++)
                for (int sx = x * map.Width / width; sx < (x + 1) * map.Width / width; sx++)
                {
                    sum += source[sy * map.Width + sx].ToVector3();
                    count++;
                }
                scaled[y * width + x] = new Color(sum / count);
            }
            map.Dispose();
            map = new Texture2D(texture.GraphicsDevice, width, height);
            map.SetData(scaled);
        }
        Register(texture, map);
        return map;
    }

    public static void Register(Texture2D texture, Texture2D map)
    {
        ArgumentNullException.ThrowIfNull(texture);
        ArgumentNullException.ThrowIfNull(map);
        maps.AddOrUpdate(texture, map);
    }

    public static Texture2D Get(Texture2D texture) =>
        texture != null && maps.TryGetValue(texture, out var map) && !map.IsDisposed ? map : null;

    public static void Bind(Effect effect, Texture2D texture)
    {
        var map = Get(texture);
        effect.Parameters["SpecularMap"]?.SetValue(map);
        effect.Parameters["UseSpecularMap"]?.SetValue(map == null ? 0f : 1f);
    }
}
