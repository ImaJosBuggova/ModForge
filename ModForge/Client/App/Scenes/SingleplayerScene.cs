using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.GUI;

namespace ModForge.Client.App.Scenes;

public class SingleplayerScene(ModForge game, string message = null) : Scene(game)
{
    private SpriteBatch batch;
    private SpriteFont font;
    private GUIPanel buttonSurface;
    private TextInput nameInput;
    private ScrollableList<string> worldList;
    private string[] saves = [];
    private string status = message;
    private bool creating;
    private int generator = 2;
    private MouseState previousMouse;
    private Task launch;
    private SingleplayerSession session;
    private string deleteCandidate;
    private readonly string[] generators = ["FlatWorldGen", "SingleBlockGen", "BaseWorldGen"];

    private int Width => Math.Min(700, GraphicsDevice.Viewport.Width - 40);
    private int Left => (GraphicsDevice.Viewport.Width - Width) / 2;
    private int Top => Math.Max(20, (GraphicsDevice.Viewport.Height - 570) / 2);
    private Rectangle Row(int index) => new(Left, Top + 70 + index * 58, Width, 48);
    private Rectangle ConfirmDeleteButton => new(Left, Top + 245, Width / 2 - 5, 48);
    private Rectangle CancelDeleteButton => new(Left + Width / 2 + 5, Top + 245, Width / 2 - 5, 48);

    public override void Initialize()
    {
        base.Initialize();
        Game.IsMouseVisible = true;
        Game.LockMouse = false;
        worldList = new ScrollableList<string>(this)
        {
            Bounds = new Rectangle(Left, Top + 70, Width, 290),
            ItemElementFactory = (save, parent) => new SavedWorldListRow(parent, save, () => RequestDelete(save)),
            EmptyText = "No saved worlds",
            Visible = true
        };
        worldList.ItemSelected += (save, _) => StartWorld(save);
        Add(worldList);
        nameInput = new TextInput(this) { Bounds = Row(1), Text = "New World", Enabled = false, Visible = false };
        GUITheme.Style(nameInput);
        Add(nameInput);
        Refresh();
    }

    protected override void LoadContent()
    {
        batch = new SpriteBatch(GraphicsDevice);
        font = Game.Content.Load<SpriteFont>("Orbitron");
        buttonSurface = new GUIPanel(this)
        {
            BackgroundColor = new Color(40, 67, 78), BorderColor = GUITheme.Border,
            BorderThickness = 1, BorderRadius = 7
        };
    }

    private void Refresh()
    {
        try
        {
            Directory.CreateDirectory(SingleplayerSession.SavesDirectory);
            saves = Directory.GetDirectories(SingleplayerSession.SavesDirectory)
                .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase).ToArray();
            worldList.SetItems(saves);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            saves = [];
            worldList.SetItems(saves);
            status = "Cannot read saves: " + exception.Message;
        }
    }

    public override void Update(GameTime gameTime)
    {
        if (nameInput.Text.Length > 32) nameInput.Text = nameInput.Text[..32];
        if (launch != null)
        {
            if (!launch.IsCompleted) return;
            try
            {
                launch.GetAwaiter().GetResult();
                Game.Scene = new GameScene(Game, loadInitialChunks: true);
                Game.Components.Add(new SingleplayerSessionControls(Game, session));
                return;
            }
            catch (Exception exception)
            {
                session.Stop();
                status = "Could not start world: " + exception.Message;
                Console.WriteLine(status);
                session = null;
                launch = null;
                worldList.Visible = worldList.Enabled = !creating;
                nameInput.Visible = nameInput.Enabled = creating;
            }
        }

        var mouse = Mouse.GetState();
        bool clicked = mouse.LeftButton == ButtonState.Released && previousMouse.LeftButton == ButtonState.Pressed;
        previousMouse = mouse;
        if (!clicked) return;
        Point point = mouse.Position;
        if (deleteCandidate != null)
        {
            if (ConfirmDeleteButton.Contains(point)) DeleteWorld();
            else if (CancelDeleteButton.Contains(point))
            {
                deleteCandidate = null;
                worldList.Visible = worldList.Enabled = true;
            }
            return;
        }
        if (creating)
        {
            if (Row(2).Contains(point)) generator = (generator + 1) % generators.Length;
            else if (Row(3).Contains(point)) CreateWorld();
            else if (Row(4).Contains(point)) SetCreating(false);
            return;
        }
        if (new Rectangle(Left, Top + 370, Width / 2 - 5, 45).Contains(point)) SetCreating(true);
        else if (new Rectangle(Left + Width / 2 + 5, Top + 370, Width / 2 - 5, 45).Contains(point)) Game.Scene = new MenuScene(Game);
    }

    private void SetCreating(bool value)
    {
        creating = value;
        worldList.Visible = worldList.Enabled = !value && deleteCandidate == null;
        nameInput.Visible = value;
        nameInput.Enabled = value;
        status = null;
        if (!value) Refresh();
    }

    private void CreateWorld()
    {
        string name = nameInput.Text.Trim();
        if (name.Length == 0 || name.Length > 32 || name.Any(character => !char.IsLetterOrDigit(character) && character != ' ' && character != '-' && character != '_'))
        {
            status = "Use 1-32 letters, numbers, spaces, hyphens or underscores.";
            return;
        }
        try
        {
            string path = Path.Combine(SingleplayerSession.SavesDirectory, name);
            if (Directory.Exists(path) || File.Exists(path)) { status = "A world with that name already exists."; return; }
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, "BaseMod.Server." + generators[generator] + ".worldgen"), "");
            SetCreating(false);
            StartWorld(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            status = "Could not create world: " + exception.Message;
        }
    }

    private void StartWorld(string save)
    {
        status = "Starting local server...";
        worldList.Visible = worldList.Enabled = false;
        nameInput.Visible = nameInput.Enabled = false;
        session = new SingleplayerSession(Game);
        launch = session.StartAsync(save);
    }

    private void RequestDelete(string save)
    {
        deleteCandidate = save;
        status = null;
        worldList.Visible = worldList.Enabled = false;
    }

    private void DeleteWorld()
    {
        string selected = deleteCandidate;
        deleteCandidate = null;
        worldList.Visible = worldList.Enabled = true;
        try
        {
            if (!saves.Contains(selected, StringComparer.Ordinal))
                throw new IOException("The selected world is no longer in the list.");
            DeleteSave(SingleplayerSession.SavesDirectory, selected);
            status = "World deleted.";
            Refresh();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            status = "Could not delete world: " + exception.Message;
        }
    }

    private static void DeleteSave(string savesDirectory, string selected)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(savesDirectory));
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(selected));
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!string.Equals(Path.GetDirectoryName(path), root, comparison))
            throw new IOException("The selected world is not an immediate child of the saves directory.");
        FileAttributes attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.Directory) == 0 || (attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("The selected world must be a regular directory, not a link.");
        Directory.Delete(path, true);
    }

    public override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(GUITheme.Background);
        batch.Begin();
        if (launch != null)
        {
            Text("LOADING WORLD", new Rectangle(Left, Top + 180, Width, 50), Color.White);
            Text(status, new Rectangle(Left, Top + 240, Width, 50), Color.White);
            batch.End();
            return;
        }
        Text(deleteCandidate != null ? "DELETE WORLD" : creating ? "CREATE WORLD" : "SINGLEPLAYER", new Rectangle(Left, Top, Width, 50), Color.White);
        if (deleteCandidate != null)
        {
            Text("Delete \"" + Path.GetFileName(deleteCandidate) + "\"?", Row(0), Color.White);
            Text("This permanently deletes the world and cannot be undone.", Row(1), Color.White);
            DrawButton(ConfirmDeleteButton, "Delete permanently");
            DrawButton(CancelDeleteButton, "Cancel");
        }
        else if (creating)
        {
            Text("World name", Row(0), Color.White);
            DrawButton(Row(2), "Generator: " + generators[generator]);
            DrawButton(Row(3), "Create and play");
            DrawButton(Row(4), "Back");
        }
        else
        {
            DrawButton(new Rectangle(Left, Top + 370, Width / 2 - 5, 45), "Create world");
            DrawButton(new Rectangle(Left + Width / 2 + 5, Top + 370, Width / 2 - 5, 45), "Back");
        }
        if (!string.IsNullOrEmpty(status)) Text(status, new Rectangle(Left, Top + 485, Width, 55), Color.White);
        batch.End();
    }

    private void DrawButton(Rectangle bounds, string text)
    {
        buttonSurface.BackgroundColor = bounds.Contains(Mouse.GetState().Position) ? new Color(55, 94, 103) : new Color(40, 67, 78);
        buttonSurface.Render(batch, bounds);
        Text(text, bounds, Color.White);
    }

    private void Text(string text, Rectangle bounds, Color color)
    {
        text = new string(text.Select(character => character >= ' ' && character <= '~' ? character : '?').ToArray());
        Vector2 size = font.MeasureString(text);
        float scale = Math.Min(1f, Math.Min((bounds.Width - 12) / Math.Max(1f, size.X), (bounds.Height - 8) / Math.Max(1f, size.Y)));
        batch.DrawString(font, text, new Vector2(bounds.Center.X, bounds.Center.Y) - size * scale / 2, color, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) batch?.Dispose();
        base.Dispose(disposing);
    }

    private sealed class SavedWorldListRow : GUIElement
    {
        private readonly string save;
        private SpriteBatch rowBatch;
        private SpriteFont rowFont;

        public SavedWorldListRow(GameObject parent, string save, Action delete) : base(parent)
        {
            this.save = save;
            int width = ((ScrollableList<string>)parent).Bounds.Width;
            Bounds = new Rectangle(0, 0, width, 48);
            var deleteButton = new Button(this)
            {
                Bounds = new Rectangle(width - 85, 0, 85, 48),
                Text = "Delete",
                TextColor = Color.Black
            };
            GUITheme.Style(deleteButton);
            deleteButton.OnClick += delete;
            Add(deleteButton);
        }

        protected override void LoadContent()
        {
            rowBatch = new SpriteBatch(GraphicsDevice);
            rowFont = Game.Content.Load<SpriteFont>("Orbitron");
            base.LoadContent();
        }

        public override void Draw(GameTime gameTime)
        {
            string text = new string(Path.GetFileName(save)
                .Select(character => character >= ' ' && character <= '~' ? character : '?').ToArray());
            Vector2 size = rowFont.MeasureString(text);
            float scale = Math.Min(1f, Math.Min((Bounds.Width - 105f) / Math.Max(1f, size.X), (Bounds.Height - 8f) / Math.Max(1f, size.Y)));
            Vector2 position = new(Bounds.X + 8, Bounds.Center.Y - size.Y * scale / 2);

            rowBatch.Begin();
            rowBatch.DrawString(rowFont, text, position, Color.White, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
            rowBatch.End();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) rowBatch?.Dispose();
            base.Dispose(disposing);
        }
    }
}