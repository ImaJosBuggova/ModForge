using System;
using System.IO;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ModForge.Client.Rendering;

/// <summary>
/// Pairs block textures with tangent-space normal maps (green up) used by the terrain shader.
/// </summary>
public static class NormalMaps
{
    private static readonly ConditionalWeakTable<Texture2D, Texture2D> maps = new();

    /// <summary>The normal map belonging to <c>name.png</c> is <c>name_n.png</c> in the same directory.</summary>
    public static string PathFor(string texturePath) => Path.Combine(Path.GetDirectoryName(texturePath) ?? "",
        Path.GetFileNameWithoutExtension(texturePath) + "_n.png");

    /// <summary>
    /// Loads the normal map next to <paramref name="texturePath"/>, reducing its original dimensions
    /// by <paramref name="qualityDivisor"/> and capping them at the albedo size. Returns null when absent.
    /// </summary>
    public static Texture2D Load(Texture2D texture, string texturePath) => Load(texture, texturePath, 1);

    public static Texture2D Load(Texture2D texture, string texturePath, int qualityDivisor)
    {
        ArgumentNullException.ThrowIfNull(texture);
        ArgumentOutOfRangeException.ThrowIfLessThan(qualityDivisor, 1);
        string path = PathFor(texturePath);
        if (!File.Exists(path)) return null;

        Texture2D normal;
        using (var stream = File.OpenRead(path))
            normal = Texture2D.FromStream(texture.GraphicsDevice, stream);
        int width = Math.Min(Math.Max(1, normal.Width / qualityDivisor), texture.Width);
        int height = Math.Min(Math.Max(1, normal.Height / qualityDivisor), texture.Height);
        if (width != normal.Width || height != normal.Height)
        {
            var source = new Color[normal.Width * normal.Height];
            normal.GetData(source);
            var scaled = Downscale(source, normal.Width, normal.Height, width, height);
            normal.Dispose();
            normal = new Texture2D(texture.GraphicsDevice, width, height);
            normal.SetData(scaled);
        }
        Register(texture, normal);
        return normal;
    }

    public static void Register(Texture2D texture, Texture2D normal)
    {
        ArgumentNullException.ThrowIfNull(texture);
        ArgumentNullException.ThrowIfNull(normal);
        maps.AddOrUpdate(texture, normal);
    }

    public static Texture2D Get(Texture2D texture) =>
        texture != null && maps.TryGetValue(texture, out var normal) && !normal.IsDisposed ? normal : null;

    /// <summary>Call for every texture drawn with the terrain effect, before applying its pass.</summary>
    public static void Bind(Effect effect, Texture2D texture)
    {
        var normal = Get(texture);
        effect.Parameters["NormalMap"]?.SetValue(normal);
        effect.Parameters["UseNormalMap"]?.SetValue(normal == null ? 0f : 1f);
    }

    // Averages directions rather than picking texels, so reduced quality levels do not alias.
    private static Color[] Downscale(Color[] source, int sourceWidth, int sourceHeight, int width, int height)
    {
        var result = new Color[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            Vector3 sum = Vector3.Zero;
            for (int sy = y * sourceHeight / height; sy < (y + 1) * sourceHeight / height; sy++)
            for (int sx = x * sourceWidth / width; sx < (x + 1) * sourceWidth / width; sx++)
                sum += source[sy * sourceWidth + sx].ToVector3() * 2f - Vector3.One;
            sum = sum.LengthSquared() > 0f ? Vector3.Normalize(sum) : Vector3.UnitZ;
            result[y * width + x] = new Color(sum * 0.5f + new Vector3(0.5f));
        }
        return result;
    }
}
