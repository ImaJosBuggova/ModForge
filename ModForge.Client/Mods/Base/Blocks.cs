using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Blocks;

namespace ModForge.Client.Mods.Base;

public abstract class ColoredBlock(GameObject parent) : Block(parent)
{
    protected abstract Color Color { get; }
    protected abstract string TextureName { get; }
    protected abstract Texture2D Texture { get; set; }

    public override void Draw(GameTime gameTime)
    {
        if (Texture == null || Texture.IsDisposed || Texture.GraphicsDevice != GraphicsDevice)
        {
            string path = Path.Combine(Path.GetDirectoryName(typeof(ColoredBlock).Assembly.Location), "Textures", TextureName + ".png");
            if (File.Exists(path))
            {
                try
                {
                    using var stream = File.OpenRead(path);
                    Texture = Texture2D.FromStream(GraphicsDevice, stream);
                }
                catch (Exception exception)
                {
                    Console.WriteLine($"Failed to load Base texture {path}: {exception.Message}");
                }
            }
            if (Texture == null || Texture.IsDisposed || Texture.GraphicsDevice != GraphicsDevice)
            {
                Texture = new Texture2D(GraphicsDevice, 1, 1);
                Texture.SetData(new[] { Color });
            }
        }

        Effect.Texture = Texture;
        base.Draw(gameTime);
    }
}

public sealed class GrassBlock(GameObject parent) : ColoredBlock(parent)
{
    private static Texture2D texture;
    protected override Color Color => new(86, 145, 65);
    protected override string TextureName => "grass";
    protected override Texture2D Texture { get => texture; set => texture = value; }
}

public sealed class DirtBlock(GameObject parent) : ColoredBlock(parent)
{
    private static Texture2D texture;
    protected override Color Color => new(126, 87, 57);
    protected override string TextureName => "dirt";
    protected override Texture2D Texture { get => texture; set => texture = value; }
}

public sealed class StoneBlock(GameObject parent) : ColoredBlock(parent)
{
    private static Texture2D texture;
    protected override Color Color => new(120, 124, 125);
    protected override string TextureName => "stone";
    protected override Texture2D Texture { get => texture; set => texture = value; }
}