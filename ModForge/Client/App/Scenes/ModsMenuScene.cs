using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.GUI;

namespace ModForge.Client.App.Scenes;

public class ModsMenuScene(ModForge modForge) : Scene(modForge)
{
    public override void Initialize()
    {
        int width = Math.Max(1, GraphicsDevice.Viewport.Width / 2);
        int x = (GraphicsDevice.Viewport.Width - width) / 2;
        int y = 30;
        int listHeight = Math.Max(48, GraphicsDevice.Viewport.Height - 230);

        Game.IsMouseVisible = true;
        Game.LockMouse = false;
        Add(new GUIText(this) { Text = "Installed client mods", Bounds = new Rectangle(x, y, width, 30) });
        y += 40;
        var status = new GUIText(this)
        {
            Text = "Changes apply to new games. Restart running games/servers.",
            Bounds = new Rectangle(x, y + listHeight + 10, width, 30)
        };
        var list = new ScrollableList<ModLoader.DiscoveredMod>(this)
        {
            Bounds = new Rectangle(x, y, width, listHeight),
            RowHeight = 48,
            RowSpacing = 4,
            EmptyText = "No client mods found.",
            BackgroundColor = GUITheme.Surface,
            BorderColor = GUITheme.Border,
            ItemElementFactory = (mod, parent) => new ModRow(parent, mod, message => status.Text = message)
        };
        Add(list);
        list.SetItems(ModLoader.DiscoveredMods.OrderBy(mod => mod.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(mod => mod.Root, StringComparer.Ordinal).ToArray());
        Add(status);

        var back = new Button(this) { Text = "Back", Bounds = new Rectangle(x, y + listHeight + 55, width, 50) };
        GUITheme.Style(back);
        back.OnClick += () => Game.Scene = new MenuScene(Game);
        Add(back);
        base.Initialize();
    }

    public override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(GUITheme.Background);
        base.Draw(gameTime);
    }

    private sealed class ModRow(GameObject parent, ModLoader.DiscoveredMod mod, Action<string> showStatus) : GUIElement(parent)
    {
        private SpriteBatch batch;
        private SpriteFont font;
        private MouseState previousMouse;

        private Rectangle ToggleBounds => new(Bounds.Right - Math.Min(150, Bounds.Width / 2), Bounds.Y,
            Math.Min(150, Bounds.Width / 2), Bounds.Height);

        protected override void LoadContent()
        {
            batch = new SpriteBatch(GraphicsDevice);
            font = Game.Content.Load<SpriteFont>("Orbitron");
            previousMouse = Mouse.GetState();
            base.LoadContent();
        }

        public override void Update(GameTime gameTime)
        {
            var mouse = Mouse.GetState();
            if (ToggleBounds.Contains(mouse.Position) && mouse.LeftButton == ButtonState.Released &&
                previousMouse.LeftButton == ButtonState.Pressed)
                Toggle();
            previousMouse = mouse;
        }

        private void Toggle()
        {
            try
            {
                ModLoader.SetEnabled(mod, !mod.Enabled);
                showStatus("Changed. Restart running games/servers.");
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"Could not change mod '{mod.Name}': {exception.Message}");
                showStatus("Could not change mod. See console for details.");
            }
        }

        public override void Draw(GameTime gameTime)
        {
            batch.Begin();
            Rectangle toggle = ToggleBounds;
            BackgroundColor = mod.Error != null ? Color.DarkGray : mod.Enabled ? new Color(34, 100, 84) : new Color(107, 54, 57);
            BorderColor = GUITheme.Border;
            BorderThickness = 1;
            BorderRadius = 6;
            DrawBackground(batch, toggle);
            DrawBorder(batch, toggle);
            DrawText(mod.Error != null ? $"{mod.Name} (unavailable)" : mod.Name,
                new Rectangle(Bounds.X + 8, Bounds.Y, Math.Max(0, toggle.X - Bounds.X - 16), Bounds.Height));
            DrawText(mod.Enabled ? "Disable" : mod.Error != null ? "Unavailable" : "Enable", toggle);
            batch.End();
        }

        private void DrawText(string text, Rectangle bounds)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            text = new string(text.Select(character => character >= ' ' && character <= '~' ? character : '?').ToArray());
            Vector2 size = font.MeasureString(text);
            float scale = Math.Min(1f, Math.Min((bounds.Width - 4f) / Math.Max(1f, size.X),
                (bounds.Height - 4f) / Math.Max(1f, size.Y)));
            Vector2 position = new Vector2(bounds.Center.X, bounds.Center.Y) - size * scale / 2;
            batch.DrawString(font, text, position, Color.White, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) batch?.Dispose();
            base.Dispose(disposing);
        }
    }
}
