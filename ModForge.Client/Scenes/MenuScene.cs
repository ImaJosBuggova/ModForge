using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.GUI;
using System.Linq;

namespace ModForge.Client.Scenes;

public class MenuScene(ModForge modForge) : Scene(modForge)
{
    public override void Initialize()
    {
        int halfWidth  = GraphicsDevice.Viewport.Width / 2;      // half screen width

        int x = halfWidth / 2;   // center horizontally
        int y = (GraphicsDevice.Viewport.Height - 375) / 2;  // center vertically

        Add(new GUIText(this) { Text = "Username", Bounds = new Rectangle(x, y - 35, halfWidth, 30) });
        var usernameInput = new TextInput(this)
        {
            Bounds = new Rectangle(x, y, halfWidth, 50),
            Text = GameSettings.Current.Username,
            MaxLength = GameSettings.MaxUsernameLength,
            CharacterAllowed = character => !char.IsControl(character) && !char.IsSurrogate(character)
        };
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
        singleplayerButton.OnClick += () => { SaveUsername(); Game.Scene = new SingleplayerScene(Game); };
        Add(singleplayerButton);

        var mpBtn = new Button(this)
        {
            Text = "Multiplayer",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50)
        };
        mpBtn.OnClick += () => { SaveUsername(); Game.Scene = new MultiplayerScene(Game); };

        Add(mpBtn);
        
        Add(new Button(this)
        {
            Text = "Mods",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50)
        });

        var settingsButton = new Button(this)
        {
            Text = "Settings",
            Bounds = new Rectangle(x, y += 70, halfWidth, 50)
        };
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
        quitBtn.OnClick += () => { SaveUsername(); Game.Exit(); };
        Add(quitBtn);

        Game.IsMouseVisible = true;
        Game.LockMouse = false;
    }

    public override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.CornflowerBlue);
        base.Draw(gameTime);
    }
}