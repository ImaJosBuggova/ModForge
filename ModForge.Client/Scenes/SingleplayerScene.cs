using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.GUI;

namespace ModForge.Client.Scenes;

public class SingleplayerScene(ModForge game, string message = null) : Scene(game)
{
    private SpriteBatch batch;
    private SpriteFont font;
    private Texture2D texture;
    private TextInput nameInput;
    private string[] saves = [];
    private string status = message;
    private int page;
    private bool creating;
    private int generator = 2;
    private MouseState previousMouse;
    private Task launch;
    private SingleplayerSession session;
    private const int PageSize = 5;
    private readonly string[] generators = ["FlatWorldGen", "SingleBlockGen", "BaseWorldGen"];

    private int Width => Math.Min(700, GraphicsDevice.Viewport.Width - 40);
    private int Left => (GraphicsDevice.Viewport.Width - Width) / 2;
    private int Top => Math.Max(20, (GraphicsDevice.Viewport.Height - 570) / 2);
    private Rectangle Row(int index) => new(Left, Top + 70 + index * 58, Width, 48);

    public override void Initialize()
    {
        base.Initialize();
        Game.IsMouseVisible = true;
        Game.LockMouse = false;
        nameInput = new TextInput(this) { Bounds = Row(1), Text = "New World", Enabled = false, Visible = false };
        Add(nameInput);
        Refresh();
    }

    protected override void LoadContent()
    {
        batch = new SpriteBatch(GraphicsDevice);
        font = Game.Content.Load<SpriteFont>("Orbitron");
        texture = Utils.BlankTexture(GraphicsDevice);
    }

    private void Refresh()
    {
        try
        {
            Directory.CreateDirectory(SingleplayerSession.SavesDirectory);
            saves = Directory.GetDirectories(SingleplayerSession.SavesDirectory)
                .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase).ToArray();
            page = Math.Clamp(page, 0, Math.Max(0, (saves.Length - 1) / PageSize));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            saves = [];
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
                Game.Scene = new GameScene(Game);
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
            }
        }

        var mouse = Mouse.GetState();
        bool clicked = mouse.LeftButton == ButtonState.Released && previousMouse.LeftButton == ButtonState.Pressed;
        previousMouse = mouse;
        if (!clicked) return;
        Point point = mouse.Position;
        if (creating)
        {
            if (Row(2).Contains(point)) generator = (generator + 1) % generators.Length;
            else if (Row(3).Contains(point)) CreateWorld();
            else if (Row(4).Contains(point)) SetCreating(false);
            return;
        }
        for (int index = 0; index < PageSize; index++)
        {
            int saveIndex = page * PageSize + index;
            if (saveIndex < saves.Length && Row(index).Contains(point)) { StartWorld(saves[saveIndex]); return; }
        }
        if (new Rectangle(Left, Top + 370, Width / 2 - 5, 45).Contains(point)) { page = Math.Max(0, page - 1); }
        else if (new Rectangle(Left + Width / 2 + 5, Top + 370, Width / 2 - 5, 45).Contains(point))
            page = Math.Min(Math.Max(0, (saves.Length - 1) / PageSize), page + 1);
        else if (new Rectangle(Left, Top + 425, Width / 2 - 5, 45).Contains(point)) SetCreating(true);
        else if (new Rectangle(Left + Width / 2 + 5, Top + 425, Width / 2 - 5, 45).Contains(point)) Game.Scene = new MenuScene(Game);
    }

    private void SetCreating(bool value)
    {
        creating = value;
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
            File.WriteAllText(Path.Combine(path, "ModForge.Server.World." + generators[generator] + ".worldgen"), "");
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
        session = new SingleplayerSession(Game);
        launch = session.StartAsync(save);
    }

    public override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.CornflowerBlue);
        batch.Begin();
        Text(creating ? "CREATE WORLD" : "SINGLEPLAYER", new Rectangle(Left, Top, Width, 50), Color.White);
        if (creating)
        {
            Text("World name", Row(0), Color.White);
            DrawButton(Row(2), "Generator: " + generators[generator]);
            DrawButton(Row(3), "Create and play");
            DrawButton(Row(4), "Back");
        }
        else
        {
            if (saves.Length == 0) Text("No saved worlds", Row(0), Color.White);
            for (int index = 0; index < PageSize && page * PageSize + index < saves.Length; index++)
                DrawButton(Row(index), Path.GetFileName(saves[page * PageSize + index]));
            DrawButton(new Rectangle(Left, Top + 370, Width / 2 - 5, 45), "Previous");
            DrawButton(new Rectangle(Left + Width / 2 + 5, Top + 370, Width / 2 - 5, 45), "Next");
            DrawButton(new Rectangle(Left, Top + 425, Width / 2 - 5, 45), "Create world");
            DrawButton(new Rectangle(Left + Width / 2 + 5, Top + 425, Width / 2 - 5, 45), "Back");
        }
        if (!string.IsNullOrEmpty(status)) Text(status, new Rectangle(Left, Top + 485, Width, 55), Color.White);
        batch.End();
    }

    private void DrawButton(Rectangle bounds, string text)
    {
        batch.Draw(texture, bounds, bounds.Contains(Mouse.GetState().Position) ? Color.LightGray : Color.White);
        Text(text, bounds, Color.Black);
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
}