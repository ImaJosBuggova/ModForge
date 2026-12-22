using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Scenes;
using ModForge.Core;

namespace ModForge.Client.GUI;

public class GameMenu : GameObject
{
    private static readonly (string Action, string Label)[] Actions =
    [
        ("MoveForward", "Forward"), ("MoveBackward", "Backward"),
        ("MoveLeft", "Left"), ("MoveRight", "Right"), ("Jump", "Jump"),
        ("Sprint", "Sprint"), ("Hit", "Attack")
    ];
    private const int Width = 620;
    private const int Height = 650;
    private readonly bool inGame;
    private SpriteBatch spriteBatch;
    private SpriteFont font;
    private TabControl settingsTabs;
    private BoolInput vsyncInput;
    private BoolInput ambientOcclusionInput;
    private SelectInput shadowQualityInput;
    private SelectInput textureQualityInput;
    private GUIPanel surface;
    private KeyboardState previousKeyboard;
    private MouseState previousMouse;
    private bool showingSettings;
    private bool draggingSensitivity;
    private bool pendingClosed;
    private bool suppressGameplayInput;
    private string bindingAction;

    public bool IsOpen { get; private set; }
    public bool BlocksGameplay => IsOpen || suppressGameplayInput;
    public event Action Closed;

    public GameMenu(Scene scene, bool inGame) : base(scene)
    {
        this.inGame = inGame;
        UpdateOrder = -10;
        DrawOrder = 100;
    }

    protected override void LoadContent()
    {
        spriteBatch = new SpriteBatch(GraphicsDevice);
        font = Game.Content.Load<SpriteFont>("Orbitron");
        surface = new GUIPanel(this)
        {
            BackgroundColor = GUITheme.Surface, BorderColor = GUITheme.Border,
            BorderThickness = 1, BorderRadius = 10
        };
        settingsTabs = new TabControl(this)
        {
            Bounds = new Rectangle(55, 82, 510, 38),
            SelectedColor = new Color(90, 190, 166),
            BorderColor = new Color(31, 35, 40),
            BorderThickness = 1,
            BorderRadius = 4
        };
        settingsTabs.AddTab("Controls");
        settingsTabs.AddTab("Video");
        vsyncInput = new BoolInput(this)
        {
            Bounds = new Rectangle(529, 260, 36, 36),
            Value = GameSettings.Current.VSync
        };
        vsyncInput.ValueChanged += enabled =>
        {
            GameSettings.Current.VSync = enabled;
            Game.ApplyVSync(enabled);
            GameSettings.Save();
        };
        ambientOcclusionInput = new BoolInput(this)
        {
            Bounds = new Rectangle(529, 432, 36, 36),
            Value = GameSettings.Current.AmbientOcclusion
        };
        ambientOcclusionInput.ValueChanged += enabled =>
        {
            GameSettings.Current.AmbientOcclusion = enabled;
            GameSettings.Save();
        };
        shadowQualityInput = new SelectInput(this)
        {
            Bounds = new Rectangle(350, 312, 215, 36),
            Font = font
        };
        shadowQualityInput.Values.Add("None", ShadowQualityLevel.None);
        shadowQualityInput.Values.Add("Low", ShadowQualityLevel.Low);
        shadowQualityInput.Values.Add("Medium", ShadowQualityLevel.Medium);
        shadowQualityInput.Values.Add("High", ShadowQualityLevel.High);
        shadowQualityInput.SelectValue(GameSettings.Current.ShadowQuality.ToString());
        shadowQualityInput.SelectionChanged += _ =>
        {
            GameSettings.Current.ShadowQuality = (ShadowQualityLevel)shadowQualityInput.SelectedValue;
            GameSettings.Save();
        };
        textureQualityInput = new SelectInput(this)
        {
            Bounds = new Rectangle(350, 372, 215, 36),
            Font = font
        };
        textureQualityInput.Values.Add("Low", TextureQualityLevel.Low);
        textureQualityInput.Values.Add("Medium", TextureQualityLevel.Medium);
        textureQualityInput.Values.Add("High", TextureQualityLevel.High);
        textureQualityInput.SelectValue(GameSettings.Current.TextureQuality.ToString());
        textureQualityInput.SelectionChanged += _ =>
        {
            GameSettings.Current.TextureQuality = (TextureQualityLevel)textureQualityInput.SelectedValue;
            GameSettings.Save();
        };
        previousKeyboard = Keyboard.GetState();
        previousMouse = Mouse.GetState();
    }

    public void ShowSettings()
    {
        IsOpen = true;
        showingSettings = true;
        bindingAction = null;
        settingsTabs?.Select(0);
        shadowQualityInput?.SelectValue(GameSettings.Current.ShadowQuality.ToString());
        textureQualityInput?.SelectValue(GameSettings.Current.TextureQuality.ToString());
        if (ambientOcclusionInput != null) ambientOcclusionInput.Value = GameSettings.Current.AmbientOcclusion;
    }

    private void Close()
    {
        IsOpen = false;
        showingSettings = false;
        bindingAction = null;
        draggingSensitivity = false;
        suppressGameplayInput = true;
        if (inGame)
        {
            var scene = (GameScene)Parent;
            Game.IsMouseVisible = scene.Player.IsDead;
            Game.LockMouse = !scene.Player.IsDead;
            if (Game.LockMouse)
                Mouse.SetPosition(Game.Window.ClientBounds.Width / 2, Game.Window.ClientBounds.Height / 2);
        }
        if (Mouse.GetState().LeftButton == ButtonState.Pressed) pendingClosed = true;
        else Closed?.Invoke();
    }

    public override void Update(GameTime gameTime)
    {
        HandleInput(Keyboard.GetState(), Mouse.GetState());
    }

    internal void HandleInput(KeyboardState keyboard, MouseState mouse)
    {
        suppressGameplayInput = false;
        if (inGame && (((GameScene)Parent).IsLoading || ((GameScene)Parent).Chat?.BlocksGameplay == true ||
                   ((GameScene)Parent).Inventory?.BlocksGameplay == true))
        {
            previousKeyboard = keyboard;
            previousMouse = mouse;
            return;
        }
        if (pendingClosed && mouse.LeftButton == ButtonState.Released)
        {
            pendingClosed = false;
            Closed?.Invoke();
        }
        bool escape = keyboard.IsKeyDown(Keys.Escape) && previousKeyboard.IsKeyUp(Keys.Escape);
        bool leftPressed = mouse.LeftButton == ButtonState.Pressed && previousMouse.LeftButton == ButtonState.Released;

        if (inGame && ((GameScene)Parent).Player.IsDead && IsOpen)
            Close();
        else if (escape)
        {
            if (bindingAction != null) bindingAction = null;
            else if (IsOpen && showingSettings && inGame) showingSettings = false;
            else if (IsOpen) Close();
            else if (inGame && !((GameScene)Parent).Player.IsDead)
            {
                IsOpen = true;
                Game.IsMouseVisible = true;
                Game.LockMouse = false;
            }
        }
        else if (IsOpen && bindingAction != null)
        {
            foreach (var key in keyboard.GetPressedKeys())
            {
                if (previousKeyboard.IsKeyUp(key) && key != Keys.Escape && key != Keys.None && key != Keys.Tab && key != Keys.F)
                {
                    GameSettings.Rebind(bindingAction, key);
                    bindingAction = null;
                    break;
                }
            }
            if (bindingAction != null)
            {
                if (leftPressed) SetMouseBinding(MouseButton.Left);
                else if (mouse.RightButton == ButtonState.Pressed && previousMouse.RightButton == ButtonState.Released)
                    SetMouseBinding(MouseButton.Right);
                else if (mouse.MiddleButton == ButtonState.Pressed && previousMouse.MiddleButton == ButtonState.Released)
                    SetMouseBinding(MouseButton.Middle);
            }
        }
        else if (IsOpen)
        {
            Point position = MenuPosition(mouse.Position);
            if (showingSettings)
            {
                settingsTabs.HandleInput(position, leftPressed);
                bool controlsTab = settingsTabs.SelectedIndex == 0;
                bool videoTab = settingsTabs.SelectedIndex == 1;
                if (videoTab)
                {
                    vsyncInput.HandleInput(position, leftPressed);
                    ambientOcclusionInput.HandleInput(position, leftPressed);
                    shadowQualityInput.HandleInput(position, leftPressed);
                    textureQualityInput.HandleInput(position, leftPressed);
                }
                var slider = new Rectangle(55, 177, 510, 30);
                if (controlsTab && leftPressed && slider.Contains(position)) draggingSensitivity = true;
                if (controlsTab && draggingSensitivity && mouse.LeftButton == ButtonState.Pressed)
                {
                    float fraction = Math.Clamp((position.X - slider.X) / (float)slider.Width, 0f, 1f);
                    GameSettings.Current.MouseSensitivity = GameSettings.MinSensitivity +
                        fraction * (GameSettings.MaxSensitivity - GameSettings.MinSensitivity);
                }
                if (draggingSensitivity && mouse.LeftButton == ButtonState.Released)
                {
                    draggingSensitivity = false;
                    GameSettings.Save();
                }
                if (leftPressed)
                {
                    if (videoTab && new Rectangle(340, 190, 55, 36).Contains(position))
                    {
                        GameSettings.Current.RenderDistance = Math.Max(WorldSettings.MinRenderDistance, GameSettings.Current.RenderDistance - 1);
                        GameSettings.Save();
                    }
                    else if (videoTab && new Rectangle(510, 190, 55, 36).Contains(position))
                    {
                        GameSettings.Current.RenderDistance = Math.Min(WorldSettings.MaxRenderDistance, GameSettings.Current.RenderDistance + 1);
                        GameSettings.Save();
                    }
                    else if (videoTab && new Rectangle(340, 482, 55, 36).Contains(position))
                    {
                        GameSettings.Current.LightDistance--;
                        GameSettings.Save();
                    }
                    else if (videoTab && new Rectangle(510, 482, 55, 36).Contains(position))
                    {
                        GameSettings.Current.LightDistance++;
                        GameSettings.Save();
                    }
                    else if (videoTab && new Rectangle(340, 525, 55, 36).Contains(position))
                    {
                        GameSettings.Current.MaxClientUps--;
                        Game.ApplyClientUps(GameSettings.Current.MaxClientUps);
                        GameSettings.Save();
                    }
                    else if (videoTab && new Rectangle(510, 525, 55, 36).Contains(position))
                    {
                        GameSettings.Current.MaxClientUps++;
                        Game.ApplyClientUps(GameSettings.Current.MaxClientUps);
                        GameSettings.Save();
                    }
                    if (controlsTab)
                        for (int index = 0; index < Actions.Length; index++)
                            if (BindingBounds(index).Contains(position)) bindingAction = Actions[index].Action;
                    if (new Rectangle(55, 566, 240, 46).Contains(position))
                    {
                        GameSettings.Current.MouseSensitivity = GameSettings.DefaultSensitivity;
                        GameSettings.Current.RenderDistance = WorldSettings.MinRenderDistance;
                        GameSettings.Current.LightDistance = GameSettings.DefaultLightDistance;
                        GameSettings.Current.MaxClientUps = GameSettings.DefaultMaxClientUps;
                        Game.ApplyClientUps(GameSettings.Current.MaxClientUps);
                        GameSettings.Current.ShadowQuality = ShadowQualityLevel.High;
                        GameSettings.Current.TextureQuality = TextureQualityLevel.High;
                        ambientOcclusionInput.Value = true;
                        vsyncInput.Value = true;
                        shadowQualityInput.SelectValue("High");
                        textureQualityInput.SelectValue("High");
                        foreach (var binding in InputManager.DefaultBindings())
                            InputManager.Bindings[binding.Key] = binding.Value;
                        GameSettings.Save();
                    }
                    if (new Rectangle(325, 566, 240, 46).Contains(position))
                    {
                        if (inGame) showingSettings = false;
                        else Close();
                    }
                }
            }
            else if (leftPressed)
            {
                if (new Rectangle(110, 245, 400, 55).Contains(position)) Close();
                else if (new Rectangle(110, 315, 400, 55).Contains(position)) showingSettings = true;
            }
        }

        previousKeyboard = keyboard;
        previousMouse = mouse;
    }

    private void SetMouseBinding(MouseButton button)
    {
        GameSettings.Rebind(bindingAction, button);
        bindingAction = null;
    }

    private float Scale => Math.Min(1f, Math.Min(GraphicsDevice.Viewport.Width / (float)Width,
        GraphicsDevice.Viewport.Height / (float)Height));

    private Vector2 Offset => new((GraphicsDevice.Viewport.Width - Width * Scale) / 2f,
        (GraphicsDevice.Viewport.Height - Height * Scale) / 2f);

    private Point MenuPosition(Point position) => new((int)((position.X - Offset.X) / Scale),
        (int)((position.Y - Offset.Y) / Scale));

    private static Rectangle BindingBounds(int index) => new(320, 222 + index * 43, 245, 36);

    public override void Draw(GameTime gameTime)
    {
        if (!IsOpen) return;
        var texture = Utils.BlankTexture(GraphicsDevice);
        spriteBatch.Begin();
        spriteBatch.Draw(texture, GraphicsDevice.Viewport.Bounds, Color.Black * 0.7f);
        spriteBatch.End();

        spriteBatch.Begin(transformMatrix: Matrix.CreateScale(Scale) * Matrix.CreateTranslation(Offset.X, Offset.Y, 0));
        surface.BackgroundColor = GUITheme.Surface;
        surface.BorderRadius = 10;
        surface.Render(spriteBatch, new Rectangle(0, 0, Width, Height));
        if (showingSettings)
        {
            DrawText("SETTINGS", new Vector2(55, 38), Color.White);
            settingsTabs.Draw(spriteBatch, font, texture, MenuPosition(Mouse.GetState().Position));
            if (settingsTabs.SelectedIndex == 0)
            {
                DrawText("Mouse sensitivity", new Vector2(55, 141), Color.White);
                DrawRight(GameSettings.Current.MouseSensitivity.ToString("0.0000"), 565, 141, Color.LightGray);
                var slider = new Rectangle(55, 187, 510, 7);
                spriteBatch.Draw(texture, slider, Color.DimGray);
                float fraction = (GameSettings.Current.MouseSensitivity - GameSettings.MinSensitivity) /
                    (GameSettings.MaxSensitivity - GameSettings.MinSensitivity);
                spriteBatch.Draw(texture, new Rectangle(slider.X, slider.Y, (int)(slider.Width * fraction), slider.Height), new Color(90, 190, 166));
                spriteBatch.Draw(texture, new Rectangle(slider.X + (int)(slider.Width * fraction) - 5, 179, 10, 23), Color.White);
                for (int index = 0; index < Actions.Length; index++)
                {
                    DrawText(Actions[index].Label, new Vector2(55, 230 + index * 43), Color.White);
                    string text = bindingAction == Actions[index].Action ? "Press a key..." : BindingName(Actions[index].Action);
                    DrawButton(BindingBounds(index), text);
                }
            }
            else if (settingsTabs.SelectedIndex == 1)
            {
                DrawText("Render distance", new Vector2(55, 200), Color.White);
                DrawButton(new Rectangle(340, 190, 55, 36), "-");
                DrawCentered(GameSettings.Current.RenderDistance.ToString(), new Rectangle(400, 190, 105, 36), Color.White);
                DrawButton(new Rectangle(510, 190, 55, 36), "+");
                DrawText("VSync", new Vector2(55, 265), Color.White);
                vsyncInput.Draw(spriteBatch);
                DrawText("Shadow quality", new Vector2(55, 320), Color.White);
                shadowQualityInput.Draw(spriteBatch);
                DrawText("Texture quality", new Vector2(55, 380), Color.White);
                textureQualityInput.Draw(spriteBatch);
                DrawText("Ambient occlusion", new Vector2(55, 440), Color.White);
                ambientOcclusionInput.Draw(spriteBatch);
                DrawText("Light distance", new Vector2(55, 492), Color.White);
                DrawButton(new Rectangle(340, 482, 55, 36), "-");
                DrawCentered(GameSettings.Current.LightDistance.ToString(), new Rectangle(400, 482, 105, 36), Color.White);
                DrawButton(new Rectangle(510, 482, 55, 36), "+");
                DrawText("Max client UPS", new Vector2(55, 535), Color.White);
                DrawButton(new Rectangle(340, 525, 55, 36), "-");
                DrawCentered(GameSettings.Current.MaxClientUps.ToString(), new Rectangle(400, 525, 105, 36), Color.White);
                DrawButton(new Rectangle(510, 525, 55, 36), "+");
            }
            DrawButton(new Rectangle(55, 566, 240, 46), "Reset defaults");
            DrawButton(new Rectangle(325, 566, 240, 46), "Back");
            if (GameSettings.LastError != null) DrawText(GameSettings.LastError, new Vector2(55, 622), Color.IndianRed);
        }
        else
        {
            DrawCentered("PAUSED", new Rectangle(0, 155, Width, 50), Color.White);
            DrawButton(new Rectangle(110, 245, 400, 55), "Resume");
            DrawButton(new Rectangle(110, 315, 400, 55), "Settings");
        }
        spriteBatch.End();
    }

    private static string BindingName(string action)
    {
        object binding = InputManager.Bindings[action];
        return binding is MouseButton button ? $"Mouse {button}" : binding.ToString();
    }

    private void DrawButton(Rectangle bounds, string text)
    {
        bool hovered = bounds.Contains(MenuPosition(Mouse.GetState().Position));
        surface.BackgroundColor = hovered ? new Color(55, 94, 103) : new Color(40, 67, 78);
        surface.BorderRadius = 6;
        surface.Render(spriteBatch, bounds);
        DrawCentered(text, bounds, Color.White);
    }

    private void DrawText(string text, Vector2 position, Color color) => spriteBatch.DrawString(font, text, position, color);

    private void DrawRight(string text, int right, int y, Color color) =>
        DrawText(text, new Vector2(right - font.MeasureString(text).X, y), color);

    private void DrawCentered(string text, Rectangle bounds, Color color)
    {
        Vector2 size = font.MeasureString(text);
        float scale = Math.Min(1f, Math.Min((bounds.Width - 16) / size.X, (bounds.Height - 8) / size.Y));
        spriteBatch.DrawString(font, text, new Vector2(bounds.Center.X, bounds.Center.Y) - size * scale / 2, color,
            0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) spriteBatch?.Dispose();
        base.Dispose(disposing);
    }
}