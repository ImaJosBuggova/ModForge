using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.API;

namespace ModForge.Client.API.GUI;

public class ScrollableList<T> : GUIElement
{
    private sealed class RowEntry(GUIElement element)
    {
        public GUIElement Element { get; } = element;
        public Dictionary<GameObject, (bool Enabled, bool Visible)> OriginalStates { get; } = [];
    }

    private SpriteBatch spriteBatch;
    private SpriteFont font;
    private RasterizerState scissorRasterizer;
    private MouseState previousMouse;
    private int previousScrollWheelValue;
    private int scrollRemainder;
    private int firstVisibleIndex;
    private IReadOnlyList<T> items = Array.Empty<T>();
    private Func<T, GameObject, GUIElement> itemElementFactory;
    private readonly List<RowEntry> rowElements = [];

    public IReadOnlyList<T> Items
    {
        get => items;
        set => SetItems(value);
    }

    public Func<T, GameObject, GUIElement> ItemElementFactory
    {
        get => itemElementFactory;
        set
        {
            if (itemElementFactory == value)
                return;

            ClearRowElements();
            itemElementFactory = value;
            CreateRowElements();
            UpdateRowElements();
        }
    }

    public new bool Enabled
    {
        get => base.Enabled;
        set
        {
            base.Enabled = value;
            UpdateRowElements();
        }
    }

    public new bool Visible
    {
        get => base.Visible;
        set
        {
            base.Visible = value;
            UpdateRowElements();
        }
    }

    public Func<T, string> ItemText { get; set; } = item => item is null ? string.Empty : item.ToString();
    public int SelectedIndex { get; private set; } = -1;
    public int RowHeight { get; set; } = 48;
    public int RowSpacing { get; set; } = 10;
    public Color TextColor { get; set; } = Color.White;
    public Color SelectedColor { get; set; } = Color.SteelBlue;
    public Color HoverColor { get; set; } = Color.Gray;
    public string EmptyText { get; set; }

    public ScrollableList(GameObject parent) : base(parent)
    {
        BackgroundColor = new Color(20, 20, 20, 150);
        BorderColor = Color.White;
        BorderThickness = 1;
        BorderRadius = 6;
    }

    public event Action<T, int> ItemSelected;

    public int FirstVisibleIndex => firstVisibleIndex;

    public int VisibleItemCount => Math.Max(0, (Bounds.Height + RowSpacing) / Math.Max(1, RowHeight + RowSpacing));

    protected override void LoadContent()
    {
        spriteBatch = new SpriteBatch(GraphicsDevice);
        font = Game.Content.Load<SpriteFont>("Orbitron");
        scissorRasterizer = new RasterizerState { ScissorTestEnable = true };
        previousMouse = Mouse.GetState();
        previousScrollWheelValue = Mouse.GetState().ScrollWheelValue;
        base.LoadContent();
    }

    public Rectangle GetItemBounds(int itemIndex)
    {
        int visibleIndex = itemIndex - firstVisibleIndex;
        if (itemIndex < firstVisibleIndex || visibleIndex >= VisibleItemCount || itemIndex >= Items.Count)
            return Rectangle.Empty;

        return new Rectangle(
            Bounds.X,
            Bounds.Y + visibleIndex * (RowHeight + RowSpacing),
            Bounds.Width,
            RowHeight);
    }

    public override void Update(GameTime gameTime)
    {
        MouseState mouse = Mouse.GetState();
        int wheelDelta = mouse.ScrollWheelValue - previousScrollWheelValue;
        previousScrollWheelValue = mouse.ScrollWheelValue;

        if (Bounds.Contains(mouse.Position) && wheelDelta != 0)
        {
            scrollRemainder += wheelDelta;
            int rows = scrollRemainder / 120;
            if (rows != 0)
            {
                firstVisibleIndex = Math.Clamp(firstVisibleIndex - rows, 0, MaximumFirstVisibleIndex);
                scrollRemainder %= 120;
            }
        }

        UpdateRowElements();
        bool clicked = mouse.LeftButton == ButtonState.Released &&
            previousMouse.LeftButton == ButtonState.Pressed;
        previousMouse = mouse;
        if (clicked && Bounds.Contains(mouse.Position))
        {
            for (int index = firstVisibleIndex; index < Items.Count && index < firstVisibleIndex + VisibleItemCount; index++)
            {
                if (!GetItemBounds(index).Contains(mouse.Position))
                    continue;

                if (ItemElementFactory != null && HasChildAtPoint(rowElements[index].Element, mouse.Position))
                    break;

                SelectedIndex = index;
                ItemSelected?.Invoke(Items[index], index);
                break;
            }
        }
    }

    public override void Draw(GameTime gameTime)
    {
        if (spriteBatch == null)
            return;

        Rectangle previousScissor = GraphicsDevice.ScissorRectangle;
        GraphicsDevice.ScissorRectangle = Rectangle.Intersect(Bounds, GraphicsDevice.Viewport.Bounds);
        spriteBatch.Begin(
            SpriteSortMode.Deferred,
            BlendState.AlphaBlend,
            SamplerState.PointClamp,
            DepthStencilState.None,
            scissorRasterizer);
        try
        {
            DrawBackground(spriteBatch, Bounds);
            DrawBorder(spriteBatch, Bounds);

            Point mousePosition = Mouse.GetState().Position;
            Texture2D rowTexture = BackgroundTexture ?? Utils.BlankTexture(GraphicsDevice);
            if (Items.Count == 0)
                DrawItemText(EmptyText, new Rectangle(Bounds.X, Bounds.Y, Bounds.Width, RowHeight));

            int end = Math.Min(Items.Count, firstVisibleIndex + VisibleItemCount);
            for (int index = firstVisibleIndex; index < end; index++)
            {
                Rectangle row = GetItemBounds(index);
                if (index == SelectedIndex)
                    DrawClippedToBounds(spriteBatch, rowTexture, row, SelectedColor);
                else if (row.Contains(mousePosition))
                    DrawClippedToBounds(spriteBatch, rowTexture, row, HoverColor);

                if (ItemElementFactory == null)
                    DrawItemText(ItemText(Items[index]), row);
            }
        }
        finally
        {
            spriteBatch.End();
            GraphicsDevice.ScissorRectangle = previousScissor;
        }
    }

    private int MaximumFirstVisibleIndex => Math.Max(0, Items.Count - VisibleItemCount);

    private void DrawItemText(string text, Rectangle bounds)
    {
        if (string.IsNullOrEmpty(text))
            return;

        text = new string(text.Select(character => character >= ' ' && character <= '~' ? character : '?').ToArray());
        Vector2 size = font.MeasureString(text);
        float scale = Math.Min(
            1f,
            Math.Min((bounds.Width - 12) / Math.Max(1f, size.X), (bounds.Height - 8) / Math.Max(1f, size.Y)));
        Vector2 position = new Vector2(bounds.Center.X, bounds.Center.Y) - size * scale / 2;
        spriteBatch.DrawString(font, text, position, TextColor, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    public void SetItems(IReadOnlyList<T> items)
    {
        bool hadSelection = SelectedIndex >= 0 && SelectedIndex < Items.Count;
        T selectedItem = hadSelection ? Items[SelectedIndex] : default;
        IReadOnlyList<T> nextItems = items ?? Array.Empty<T>();
        bool unchanged = Items.SequenceEqual(nextItems);
        this.items = nextItems;
        SelectedIndex = -1;
        if (hadSelection)
        {
            for (int index = 0; index < Items.Count; index++)
            {
                if (!EqualityComparer<T>.Default.Equals(Items[index], selectedItem))
                    continue;

                SelectedIndex = index;
                break;
            }
        }

        if (!unchanged)
        {
            ClearRowElements();
            CreateRowElements();
        }

        firstVisibleIndex = Math.Clamp(firstVisibleIndex, 0, MaximumFirstVisibleIndex);
        UpdateRowElements();
    }

    private void CreateRowElements()
    {
        if (itemElementFactory == null)
            return;

        foreach (T item in Items)
        {
            GUIElement element = itemElementFactory(item, this)
                ?? throw new InvalidOperationException("The item element factory returned null.");
            var entry = new RowEntry(element);
            rowElements.Add(entry);
            Add(element);
            CaptureOriginalStates(entry, element);
        }
    }

    private void ClearRowElements()
    {
        foreach (RowEntry entry in rowElements)
        {
            RemoveDescendants(entry.Element);
            Remove(entry.Element);
        }

        rowElements.Clear();
    }

    private static void CaptureOriginalStates(RowEntry entry, GameObject component)
    {
        entry.OriginalStates[component] = (
            component.Enabled,
            component is not DrawableGameComponent drawable || drawable.Visible);
        foreach (GameObject child in component)
            CaptureOriginalStates(entry, child);
    }

    private void UpdateRowElements()
    {
        firstVisibleIndex = Math.Clamp(firstVisibleIndex, 0, MaximumFirstVisibleIndex);
        for (int index = 0; index < rowElements.Count; index++)
        {
            RowEntry entry = rowElements[index];
            Rectangle rowBounds = GetItemBounds(index);
            Rectangle oldBounds = entry.Element.Bounds;
            int offsetX = rowBounds.X - oldBounds.X;
            int offsetY = rowBounds.Y - oldBounds.Y;
            TranslateDescendants(entry.Element, offsetX, offsetY);
            entry.Element.Bounds = rowBounds;
            SetRowActive(entry, entry.Element, !rowBounds.IsEmpty && Enabled && Visible);
        }
    }

    private static void TranslateDescendants(GameObject component, int offsetX, int offsetY)
    {
        foreach (GameObject child in component)
        {
            if (child is Object2D child2D)
                child2D.Bounds = new Rectangle(
                    child2D.Bounds.X + offsetX,
                    child2D.Bounds.Y + offsetY,
                    child2D.Bounds.Width,
                    child2D.Bounds.Height);
            TranslateDescendants(child, offsetX, offsetY);
        }
    }

    private static void SetRowActive(RowEntry entry, GameObject component, bool active)
    {
        if (!entry.OriginalStates.TryGetValue(component, out (bool Enabled, bool Visible) originalState))
        {
            originalState = (
                component.Enabled,
                component is not DrawableGameComponent newDrawable || newDrawable.Visible);
            entry.OriginalStates[component] = originalState;
        }

        (bool enabled, bool visible) = originalState;
        component.Enabled = active && enabled;
        if (component is DrawableGameComponent drawable)
            drawable.Visible = active && visible;
        foreach (GameObject child in component)
            SetRowActive(entry, child, active);
    }

    private static bool HasChildAtPoint(GameObject component, Point point)
    {
        foreach (GameObject child in component)
        {
            bool visible = child is not DrawableGameComponent drawable || drawable.Visible;
            if (child is Object2D child2D && child.Enabled && visible && child2D.Bounds.Contains(point))
                return true;
            if (HasChildAtPoint(child, point))
                return true;
        }

        return false;
    }

    private static void RemoveDescendants(GameObject component)
    {
        foreach (GameObject child in component.ToArray())
        {
            RemoveDescendants(child);
            component.Remove(child);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            spriteBatch?.Dispose();
            scissorRasterizer?.Dispose();
        }
        base.Dispose(disposing);
    }
}
