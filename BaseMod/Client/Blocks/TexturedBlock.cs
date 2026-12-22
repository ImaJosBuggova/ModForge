using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client;
using ModForge.Client.Blocks;
using ModForge.Client.Rendering;

namespace BaseMod.Client;

public abstract class TexturedBlock<TBlock>(GameObject parent) : Block(parent), IChunkBatchedBlock
    where TBlock : TexturedBlock<TBlock>
{
    private static readonly Dictionary<(string name, TextureQualityLevel quality), Texture2D> textures = new();
    private static readonly Dictionary<Texture2D, (Color[] pixels, int frames, int frame)> animations = new();

    protected abstract Color FallbackColor { get; }
    protected abstract string TextureName { get; }
    protected virtual string TextureNameForFace(int face) => TextureName;
    protected virtual Color TextureTint(string textureName) => Color.White;
    protected virtual bool AnimateTexture => false;

    public Texture2D GetChunkTexture() => GetChunkTexture(0);

    public Texture2D GetChunkTexture(int face)
    {
        string textureName = TextureNameForFace(face);
        var quality = GameSettings.Current.TextureQuality;
        var textureKey = (textureName, quality);
        if (!textures.TryGetValue(textureKey, out var texture) || texture == null ||
            texture.IsDisposed || texture.GraphicsDevice != GraphicsDevice)
        {
            if (texture != null) animations.Remove(texture);
            string modDirectory = Path.GetDirectoryName(typeof(TBlock).Assembly.Location);
            string textureDirectory = Path.Combine(modDirectory, "Assets", "Textures");
            string blockCustomPath = Path.Combine(textureDirectory, TextureName + ".png");
            string customPath = Path.Combine(textureDirectory, textureName + ".png");
            string legacyDirectory = Path.Combine(modDirectory, "Textures");
            string legacyBlockCustomPath = Path.Combine(legacyDirectory, TextureName + ".png");
            string legacyCustomPath = Path.Combine(legacyDirectory, textureName + ".png");
            string packagedPath = Path.Combine(textureDirectory, "Blocks", textureName + ".png");
            string path = File.Exists(blockCustomPath) ? blockCustomPath :
                File.Exists(customPath) ? customPath :
                File.Exists(legacyBlockCustomPath) ? legacyBlockCustomPath :
                File.Exists(legacyCustomPath) ? legacyCustomPath : packagedPath;
            if (File.Exists(path))
            {
                try
                {
                    using var stream = File.OpenRead(path);
                    texture = Texture2D.FromStream(GraphicsDevice, stream);
                    if (AnimateTexture && texture.Height > texture.Width && texture.Height % texture.Width == 0)
                    {
                        int size = texture.Width;
                        int frames = texture.Height / size;
                        var sourcePixels = new Color[size * size * frames];
                        texture.GetData(sourcePixels);
                        texture.Dispose();
                        int scaledSize = ScaledDimension(size, quality);
                        var pixels = new Color[scaledSize * scaledSize * frames];
                        for (int frame = 0; frame < frames; frame++)
                            ResizePixels(sourcePixels.AsSpan(frame * size * size, size * size), size, size,
                                pixels.AsSpan(frame * scaledSize * scaledSize, scaledSize * scaledSize), scaledSize, scaledSize);
                        texture = new Texture2D(GraphicsDevice, scaledSize, scaledSize);
                        texture.SetData(0, null, pixels, 0, scaledSize * scaledSize);
                        animations.Add(texture, (pixels, frames, 0));
                    }
                    else if (quality != TextureQualityLevel.High)
                    {
                        int width = texture.Width;
                        int height = texture.Height;
                        int scaledWidth = ScaledDimension(width, quality);
                        int scaledHeight = ScaledDimension(height, quality);
                        if (scaledWidth != width || scaledHeight != height)
                        {
                            var sourcePixels = new Color[width * height];
                            texture.GetData(sourcePixels);
                            var scaledPixels = new Color[scaledWidth * scaledHeight];
                            ResizePixels(sourcePixels, width, height, scaledPixels, scaledWidth, scaledHeight);
                            texture.Dispose();
                            texture = new Texture2D(GraphicsDevice, scaledWidth, scaledHeight);
                            texture.SetData(scaledPixels);
                        }
                    }
                    var tint = TextureTint(textureName);
                    if (tint != Color.White)
                    {
                        var pixels = new Color[texture.Width * texture.Height];
                        texture.GetData(pixels);
                        for (int index = 0; index < pixels.Length; index++)
                        {
                            var pixel = pixels[index];
                            pixels[index] = new Color(
                                (byte)(pixel.R * tint.R / 255),
                                (byte)(pixel.G * tint.G / 255),
                                (byte)(pixel.B * tint.B / 255),
                                pixel.A);
                        }
                        texture.SetData(pixels);
                    }
                    if (!animations.ContainsKey(texture)) LoadMaterialMaps(texture, path, quality);
                }
                catch (Exception exception)
                {
                    Console.WriteLine($"Failed to load Base texture {path}: {exception.Message}");
                }
            }

            if (texture == null || texture.IsDisposed || texture.GraphicsDevice != GraphicsDevice)
            {
                texture = new Texture2D(GraphicsDevice, 1, 1);
                texture.SetData(new[] { FallbackColor });
            }
            textures[textureKey] = texture;
        }

        return texture;
    }

    private static void LoadMaterialMaps(Texture2D texture, string texturePath, TextureQualityLevel quality)
    {
        int divisor = quality switch
        {
            TextureQualityLevel.High => 1,
            TextureQualityLevel.Medium => 2,
            _ => 4
        };
        try { NormalMaps.Load(texture, texturePath, divisor); }
        catch (Exception exception)
        {
            Console.WriteLine($"Failed to load Base normal map for {texturePath}: {exception.Message}");
        }
        try { SpecularMaps.Load(texture, texturePath, divisor); }
        catch (Exception exception)
        {
            Console.WriteLine($"Failed to load Base specular map for {texturePath}: {exception.Message}");
        }
    }

    public override void Draw(GameTime gameTime)
    {
        Effect.Texture = GetChunkTexture();
        if (this is IAnimatedChunkBatchedBlock animated) animated.UpdateChunkTexture(Effect.Texture, gameTime);
        base.Draw(gameTime);
    }

    protected void AdvanceTexture(Texture2D texture, GameTime gameTime)
    {
        if (!animations.TryGetValue(texture, out var animation)) return;
        int frame = (int)(gameTime.TotalGameTime.TotalSeconds * 8 % animation.frames);
        if (frame == animation.frame) return;
        int length = texture.Width * texture.Height;
        texture.SetData(0, null, animation.pixels, frame * length, length);
        animations[texture] = (animation.pixels, animation.frames, frame);
    }

    private static int ScaledDimension(int dimension, TextureQualityLevel quality) =>
        Math.Max(1, dimension / (quality switch
        {
            TextureQualityLevel.High => 1,
            TextureQualityLevel.Medium => 2,
            _ => 4
        }));

    private static void ResizePixels(ReadOnlySpan<Color> source, int sourceWidth, int sourceHeight,
        Span<Color> destination, int destinationWidth, int destinationHeight)
    {
        for (int y = 0; y < destinationHeight; y++)
        for (int x = 0; x < destinationWidth; x++)
        {
            int sourceX = x * sourceWidth / destinationWidth;
            int sourceY = y * sourceHeight / destinationHeight;
            destination[y * destinationWidth + x] = source[sourceY * sourceWidth + sourceX];
        }
    }
}
