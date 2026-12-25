using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.API;

namespace ModForge.Client.API.GUI;

public class TabControl(GameObject parent) : GUIElement(parent)
{
    private readonly List<string> tabs = [];

    public Color SelectedColor { get; set; } = new(90, 190, 166);
    public IReadOnlyList<string> Tabs => tabs;
    public int SelectedIndex { get; private set; } = -1;
    public string SelectedTab => SelectedIndex >= 0 ? tabs[SelectedIndex] : null;
    public event Action<int> SelectedIndexChanged;

    public void AddTab(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("A tab title is required.", nameof(title));

        tabs.Add(title);
        if (SelectedIndex < 0)
            Select(0);
    }

    public bool Select(int index)
    {
        if ((uint)index >= (uint)tabs.Count || index == SelectedIndex)
            return false;

        SelectedIndex = index;
        SelectedIndexChanged?.Invoke(index);
        return true;
    }

    public bool HandleInput(Point position, bool leftPressed)
    {
        if (!leftPressed || tabs.Count == 0 || !Bounds.Contains(position))
            return false;

        if (Bounds.Width <= 0)
            return false;

        int index = Math.Min(tabs.Count - 1, (position.X - Bounds.X) * tabs.Count / Bounds.Width);
        return Select(index);
    }

    public void Draw(SpriteBatch spriteBatch, SpriteFont font, Texture2D texture, Point pointer)
    {
        if (tabs.Count == 0 || Bounds.Width <= 0 || Bounds.Height <= 0)
            return;

        Color? originalBackgroundColor = BackgroundColor;
        BackgroundTexture = texture;
        for (int index = 0; index < tabs.Count; index++)
        {
            int left = Bounds.X + Bounds.Width * index / tabs.Count;
            int right = Bounds.X + Bounds.Width * (index + 1) / tabs.Count;
            var tabBounds = new Rectangle(left, Bounds.Y, right - left, Bounds.Height);
            bool hovered = tabBounds.Contains(pointer);
            Color fill = index == SelectedIndex
                ? SelectedColor
                : hovered ? new Color(81, 93, 98) : new Color(57, 65, 70);
            BackgroundColor = fill;
            DrawBackground(spriteBatch, tabBounds);
            DrawBorder(spriteBatch, tabBounds);

            Vector2 size = font.MeasureString(tabs[index]);
            float scale = Math.Max(0f, Math.Min(1f,
                Math.Min((tabBounds.Width - 12) / size.X, (tabBounds.Height - 8) / size.Y)));
            spriteBatch.DrawString(font, tabs[index],
                new Vector2(tabBounds.Center.X, tabBounds.Center.Y) - size * scale / 2,
                index == SelectedIndex ? Color.White : Color.LightGray,
                0, Vector2.Zero, scale, SpriteEffects.None, 0);
        }
        BackgroundColor = originalBackgroundColor;
    }

}
