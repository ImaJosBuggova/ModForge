using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

public abstract class TexturedBlock<TBlock>(GameObject parent) : Block(parent), IChunkBatchedBlock
    where TBlock : TexturedBlock<TBlock>
{
    private static readonly Dictionary<string, Texture2D> textures = new(StringComparer.Ordinal);

    protected abstract Color FallbackColor { get; }
    protected abstract string TextureName { get; }
    protected virtual string TextureNameForFace(int face) => TextureName;
    protected virtual Color TextureTint(string textureName) => Color.White;

    public Texture2D GetChunkTexture() => GetChunkTexture(0);

    public Texture2D GetChunkTexture(int face)
    {
        string textureName = TextureNameForFace(face);
        if (!textures.TryGetValue(textureName, out var texture) || texture == null ||
            texture.IsDisposed || texture.GraphicsDevice != GraphicsDevice)
        {
            string textureDirectory = Path.Combine(Path.GetDirectoryName(typeof(TBlock).Assembly.Location), "Textures");
            string blockCustomPath = Path.Combine(textureDirectory, TextureName + ".png");
            string customPath = Path.Combine(textureDirectory, textureName + ".png");
            string packagedPath = Path.Combine(textureDirectory, "block", textureName + ".png");
            string path = File.Exists(blockCustomPath) ? blockCustomPath :
                File.Exists(customPath) ? customPath : packagedPath;
            if (File.Exists(path))
            {
                try
                {
                    using var stream = File.OpenRead(path);
                    texture = Texture2D.FromStream(GraphicsDevice, stream);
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
            textures[textureName] = texture;
        }

        return texture;
    }

    public override void Draw(GameTime gameTime)
    {
        Effect.Texture = GetChunkTexture();
        base.Draw(gameTime);
    }
}
