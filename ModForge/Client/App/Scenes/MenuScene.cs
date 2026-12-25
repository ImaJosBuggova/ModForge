using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.GUI;
using System.Linq;

namespace ModForge.Client.App.Scenes;

public class MenuScene(ModForge modForge) : Scene(modForge)
{
    public override void Initialize()
    {
        int halfWidth = System.Math.Max(1, System.Math.Min(560, GraphicsDevice.Viewport.Width - 64));

        int x = (GraphicsDevice.Viewport.Width - halfWidth) / 2;
        int y = (GraphicsDevice.Viewport.Height - 405) / 2;

        Add(new GUIPanel(this)
        {
            Bounds = new Rectangle(x - 24, y - 100, halfWidth + 48, 510),
            BackgroundColor = GUITheme.Surface, BorderColor = GUITheme.Border,
            BorderThickness = 1, BorderRadius = 14, DrawOrder = -1
        });
        Add(new GUIText(this) { Text = "MODFORGE", Bounds = new Rectangle(x, y - 76, halfWidth, 32), Color = new Color(151, 221, 211) });

        Add(new GUIText(this) { Text = "Username", Bounds = new Rectangle(x, y - 35, halfWidth, 30) });
        var usernameInput = new TextInput(this)
        {
            Bounds = new Rectangle(x, y, halfWidth, 50),
            Text = GameSettings.Current.Username,
            MaxLength = GameSettings.MaxUsernameLength,
            CharacterAllowed = character => !char.IsControl(character) && !char.IsSurrogate(character)
        };
        GUITheme.Style(usernameInput);
        usernameInput.TextChanged += text =>
        {
            if (text.Length == 0) return;
            GameSettings.Current.Username = text;
            GameSettings.Save();
        };
        Add(usernameInput);
        void SaveUsername()
        {
            GameSettings.Current.Username = GameSettings.NormalizeUsername(usernameInput.Text);
            GameSettings.Save();
        }

        var singleplayerButton = new Button(this)
        {
            Text = "Singleplayer",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50)
        };
        GUITheme.Style(singleplayerButton);
        singleplayerButton.OnClick += () => { SaveUsername(); Game.Scene = new SingleplayerScene(Game); };
        Add(singleplayerButton);

        var mpBtn = new Button(this)
        {
            Text = "Multiplayer",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50)
        };
        GUITheme.Style(mpBtn);
        mpBtn.OnClick += () => { SaveUsername(); Game.Scene = new MultiplayerScene(Game); };

        Add(mpBtn);
        
        var modsButton = new Button(this)
        {
            Text = "Mods",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50)
        };
        GUITheme.Style(modsButton);
        modsButton.OnClick += () => { SaveUsername(); Game.Scene = new ModsMenuScene(Game); };
        Add(modsButton);

        var settingsButton = new Button(this)
        {
            Text = "Settings",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50)
        };
        GUITheme.Style(settingsButton);
        Add(settingsButton);

        var settingsMenu = new GameMenu(this, false);
        settingsMenu.Closed += () =>
        {
            foreach (var button in this.OfType<Button>()) button.Enabled = true;
            usernameInput.Enabled = true;
        };
        settingsButton.OnClick += () =>
        {
            foreach (var button in this.OfType<Button>()) button.Enabled = false;
            usernameInput.Enabled = false;
            settingsMenu.ShowSettings();
        };
        Add(settingsMenu);

        var quitBtn = new Button(this)
        {
            Text = "Quit",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50)
        };
        GUITheme.Style(quitBtn);
        quitBtn.OnClick += () => { SaveUsername(); Game.Exit(); };
        Add(quitBtn);

        Game.IsMouseVisible = true;
        Game.LockMouse = false;
    }

    public override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(GUITheme.Background);
        base.Draw(gameTime);
    }
}