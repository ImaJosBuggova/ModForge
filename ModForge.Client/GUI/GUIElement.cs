using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ModForge.Client.GUI;

/// <summary>A 2D control with an optional tinted background and an inset border.</summary>
public class GUIElement(GameObject parent) : Object2D(parent)
{
    public Texture2D BackgroundTexture { get; set; }
    // Null means no color fill; a texture without a color is drawn white.
    public Color? BackgroundColor { get; set; }
    public Color BorderColor { get; set; } = Color.White;
    public int BorderThickness { get; set; }
    public int BorderRadius { get; set; }

    protected void DrawBackground(SpriteBatch batch) => DrawBackground(batch, Bounds);

    protected void DrawBackground(SpriteBatch batch, Rectangle bounds) =>
        DrawBackground(batch, bounds, Color.White);

    protected void DrawBackground(SpriteBatch batch, Rectangle bounds, Color tint)
    {
        if (BackgroundTexture == null && BackgroundColor == null)
            return;

        DrawRoundedTexture(batch, BackgroundTexture ?? Utils.BlankTexture(GraphicsDevice),
            bounds, bounds, BackgroundColor.GetValueOrDefault(Color.White) * tint);
    }

    protected void DrawBorder(SpriteBatch batch) => DrawBorder(batch, Bounds);

    protected void DrawBorder(SpriteBatch batch, Rectangle bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0 || BorderThickness <= 0 || BorderColor.A == 0)
            return;

        int thickness = Math.Min(BorderThickness, (Math.Min(bounds.Width, bounds.Height) + 1) / 2);
        int radius = ClampRadius(bounds, BorderRadius);
        Texture2D pixel = Utils.BlankTexture(GraphicsDevice);
        Rectangle inner = new(bounds.X + thickness, bounds.Y + thickness,
            bounds.Width - 2 * thickness, bounds.Height - 2 * thickness);
        int innerRadius = Math.Max(0, radius - thickness);

        if (radius == 0)
        {
            batch.Draw(pixel, new Rectangle(bounds.Left, bounds.Top, bounds.Width, thickness), BorderColor);
            int bottomHeight = Math.Min(thickness, bounds.Height - thickness);
            if (bottomHeight > 0)
                batch.Draw(pixel, new Rectangle(bounds.Left, bounds.Bottom - bottomHeight, bounds.Width, bottomHeight), BorderColor);
            if (inner.Height > 0)
            {
                batch.Draw(pixel, new Rectangle(bounds.Left, inner.Top, thickness, inner.Height), BorderColor);
                int rightWidth = Math.Min(thickness, bounds.Width - thickness);
                if (rightWidth > 0)
                    batch.Draw(pixel, new Rectangle(bounds.Right - rightWidth, inner.Top, rightWidth, inner.Height), BorderColor);
            }
            return;
        }

        for (int y = 0; y < bounds.Height; y++)
        {
            int outerInset = GetCornerInset(bounds.Width, bounds.Height, radius, y);
            int left = bounds.Left + outerInset;
            int right = bounds.Right - outerInset;
            int innerY = y - thickness;
            if (inner.Width <= 0 || inner.Height <= 0 || innerY < 0 || innerY >= inner.Height)
            {
                DrawSpan(batch, pixel, left, right, bounds.Y + y, BorderColor);
                continue;
            }

            int innerInset = GetCornerInset(inner.Width, inner.Height, innerRadius, innerY);
            DrawSpan(batch, pixel, left, inner.Left + innerInset, bounds.Y + y, BorderColor);
            DrawSpan(batch, pixel, inner.Right - innerInset, right, bounds.Y + y, BorderColor);
        }
    }

    // Draw another texture within this element's rounded outline (e.g. select arrows).
    protected void DrawClippedToBounds(SpriteBatch batch, Texture2D texture, Rectangle destination, Color color) =>
        DrawRoundedTexture(batch, texture, destination, Bounds, color);

    private void DrawRoundedTexture(SpriteBatch batch, Texture2D texture, Rectangle destination, Rectangle clip, Color color)
    {
        if (destination.Width <= 0 || destination.Height <= 0 || clip.Width <= 0 || clip.Height <= 0 || color.A == 0)
            return;

        int radius = ClampRadius(clip, BorderRadius);
        Rectangle intersection = Rectangle.Intersect(destination, clip);
        if (intersection.Width <= 0 || intersection.Height <= 0)
            return;
        if (radius == 0 && intersection == destination)
        {
            batch.Draw(texture, destination, color);
            return;
        }

        for (int y = intersection.Top; y < intersection.Bottom; y++)
        {
            int inset = GetCornerInset(clip.Width, clip.Height, radius, y - clip.Top);
            int left = Math.Max(intersection.Left, clip.Left + inset);
            int right = Math.Min(intersection.Right, clip.Right - inset);
            if (right <= left)
                continue;

            int sourceLeft = (int)((long)(left - destination.Left) * texture.Width / destination.Width);
            int sourceRight = (int)(((long)(right - destination.Left) * texture.Width + destination.Width - 1) / destination.Width);
            int sourceY = (int)((long)(y - destination.Top) * texture.Height / destination.Height);
            Rectangle source = new(sourceLeft, sourceY, Math.Max(1, sourceRight - sourceLeft), 1);
            batch.Draw(texture, new Rectangle(left, y, right - left, 1), source, color);
        }
    }

    private static void DrawSpan(SpriteBatch batch, Texture2D pixel, int left, int right, int y, Color color)
    {
        if (right > left)
            batch.Draw(pixel, new Rectangle(left, y, right - left, 1), color);
    }

    private static int ClampRadius(Rectangle bounds, int radius) =>
        Math.Clamp(radius, 0, Math.Min(bounds.Width, bounds.Height) / 2);

    internal static int GetCornerInset(int width, int height, int radius, int y)
    {
        radius = Math.Clamp(radius, 0, Math.Min(width, height) / 2);
        int edgeDistance = Math.Min(y, height - 1 - y);
        if (radius == 0 || edgeDistance >= radius)
            return 0;

        double dy = radius - edgeDistance - 0.5;
        return Math.Max(0, (int)Math.Ceiling(radius - Math.Sqrt(radius * (double)radius - dy * dy) - 0.5));
    }
}
