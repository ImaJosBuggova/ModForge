using System;
using System.Linq;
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
    private const int Height = 700;
    private readonly bool inGame;
    private SpriteBatch spriteBatch;
    private SpriteFont font;
    private TabControl settingsTabs;
    private BoolInput vsyncInput;
    private BoolInput ambientOcclusionInput;
    private SelectInput shadowQualityInput;
    private SelectInput textureQualityInput;
    private SelectInput antiAliasingInput;
    private SelectInput clientUpsInput;
    private SelectInput fpsInput;
    private SelectInput resolutionInput;
    private SelectInput windowModeInput;
    private SelectInput gpuInput;
    private bool displayPage;
    private string displayError;
    private string activeRenderer;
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
        settingsTabs.AddTab("Gameplay");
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
            Bounds = new Rectangle(529, 469, 36, 36),
            Value = GameSettings.Current.AmbientOcclusion
        };
        ambientOcclusionInput.ValueChanged += enabled =>
        {
            GameSettings.Current.AmbientOcclusion = enabled;
            GameSettings.Save();
        };
        antiAliasingInput = new SelectInput(this) { Bounds = new Rectangle(350, 300, 215, 36), Font = font };
        var supportedSamples = GraphicsSelection.SupportedMultisampleCounts(GraphicsAdapter.DefaultAdapter);
        foreach (int samples in supportedSamples)
            antiAliasingInput.Values.Add(samples == 0 ? "Off" : $"{samples}x MSAA", samples);
        int selectedSamples = supportedSamples.Contains(GameSettings.Current.AntiAliasingSamples)
            ? GameSettings.Current.AntiAliasingSamples : supportedSamples.Last();
        antiAliasingInput.SelectValue(selectedSamples == 0 ? "Off" : $"{selectedSamples}x MSAA");
        antiAliasingInput.SelectionChanged += _ =>
        {
            int requested = (int)antiAliasingInput.SelectedValue;
            if (!Game.ApplyAntiAliasing(requested))
            {
                int applied = GraphicsDevice.PresentationParameters.MultiSampleCount;
                antiAliasingInput.SelectValue(applied == 0 ? "Off" : $"{applied}x MSAA");
                Console.Error.WriteLine("Could not apply anti-aliasing setting.");
            }
        };
        shadowQualityInput = new SelectInput(this)
        {
            Bounds = new Rectangle(350, 350, 215, 36),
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
            Bounds = new Rectangle(350, 410, 215, 36),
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
        clientUpsInput = new SelectInput(this) { Bounds = new Rectangle(350, 190, 215, 36), Font = font };
        fpsInput = new SelectInput(this) { Bounds = new Rectangle(350, 560, 215, 36), Font = font };
        foreach (int rate in GameSettings.UpsOptions)
            clientUpsInput.Values.Add(rate.ToString(), rate);
        foreach (int rate in GameSettings.FpsOptions)
            fpsInput.Values.Add(rate.ToString(), rate);
        clientUpsInput.SelectValue(GameSettings.Current.MaxClientUps.ToString());
        fpsInput.SelectValue(GameSettings.Current.MaxFps.ToString());
        clientUpsInput.SelectionChanged += _ =>
        {
            GameSettings.Current.MaxClientUps = (int)clientUpsInput.SelectedValue;
            GameSettings.Save();
        };
        fpsInput.SelectionChanged += _ =>
        {
            GameSettings.Current.MaxFps = (int)fpsInput.SelectedValue;
            GameSettings.Save();
        };
        resolutionInput = new SelectInput(this) { Bounds = new Rectangle(350, 190, 215, 36), Font = font };
        var modes = GraphicsAdapter.DefaultAdapter.SupportedDisplayModes
            .Select(mode => (mode.Width, mode.Height))
            .Append((Width: GameSettings.Current.ResolutionWidth, Height: GameSettings.Current.ResolutionHeight))
            .Append((Width: 1280, Height: 720))
            .Append((Width: 1920, Height: 1080))
            .Distinct().Where(mode => mode.Width >= 640 && mode.Height >= 360)
            .OrderBy(mode => mode.Width).ThenBy(mode => mode.Height);
        foreach (var mode in modes)
            resolutionInput.Values.Add($"{mode.Width}x{mode.Height}", mode);
        resolutionInput.SelectValue($"{GameSettings.Current.ResolutionWidth}x{GameSettings.Current.ResolutionHeight}");
        resolutionInput.SelectionChanged += _ =>
        {
            int previousWidth = GameSettings.Current.ResolutionWidth;
            int previousHeight = GameSettings.Current.ResolutionHeight;
            var (width, height) = ((int, int))resolutionInput.SelectedValue;
            GameSettings.Current.ResolutionWidth = width;
            GameSettings.Current.ResolutionHeight = height;
            if (!ApplyDisplay())
            {
                GameSettings.Current.ResolutionWidth = previousWidth;
                GameSettings.Current.ResolutionHeight = previousHeight;
                resolutionInput.SelectValue($"{previousWidth}x{previousHeight}");
                RestoreDisplay();
            }
        };
        windowModeInput = new SelectInput(this) { Bounds = new Rectangle(350, 250, 215, 36), Font = font };
        windowModeInput.Values.Add("Windowed", WindowMode.Windowed);
        windowModeInput.Values.Add("Borderless", WindowMode.Borderless);
        windowModeInput.Values.Add("Fullscreen", WindowMode.Fullscreen);
        windowModeInput.SelectValue(GameSettings.Current.WindowMode.ToString());
        windowModeInput.SelectionChanged += _ =>
        {
            var previous = GameSettings.Current.WindowMode;
            GameSettings.Current.WindowMode = (WindowMode)windowModeInput.SelectedValue;
            if (!ApplyDisplay())
            {
                GameSettings.Current.WindowMode = previous;
                windowModeInput.SelectValue(previous.ToString());
                RestoreDisplay();
            }
        };
        gpuInput = new SelectInput(this) { Bounds = new Rectangle(350, 310, 215, 36), Font = font };
        foreach (var device in GraphicsSelection.Devices())
            gpuInput.Values.Add(device.Label, device.Id);
        var selectedGpu = gpuInput.Values.FirstOrDefault(entry => (string)entry.Value == GameSettings.Current.GraphicsDevice);
        if (selectedGpu.Key != null) gpuInput.SelectValue(selectedGpu.Key);
        gpuInput.SelectionChanged += _ =>
        {
            GameSettings.Current.GraphicsDevice = (string)gpuInput.SelectedValue;
            GameSettings.Save();
        };
        activeRenderer = GraphicsSelection.ActiveRenderer();
        previousKeyboard = Keyboard.GetState();
        previousMouse = Mouse.GetState();
    }

    public void ShowSettings()
    {
        IsOpen = true;
        showingSettings = true;
        displayPage = false;
        bindingAction = null;
        settingsTabs?.Select(0);
        shadowQualityInput?.SelectValue(GameSettings.Current.ShadowQuality.ToString());
        textureQualityInput?.SelectValue(GameSettings.Current.TextureQuality.ToString());
        if (antiAliasingInput != null)
            antiAliasingInput.SelectValue(GameSettings.Current.AntiAliasingSamples == 0 ? "Off" : $"{GameSettings.Current.AntiAliasingSamples}x MSAA");
        clientUpsInput?.SelectValue(GameSettings.Current.MaxClientUps.ToString());
        fpsInput?.SelectValue(GameSettings.Current.MaxFps.ToString());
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
                bool gameplayTab = settingsTabs.SelectedIndex == 2;
                if (videoTab && displayPage)
                {
                    if (GameSettings.Current.WindowMode != WindowMode.Borderless)
                        resolutionInput.HandleInput(position, leftPressed);
                    windowModeInput.HandleInput(position, leftPressed);
                    gpuInput.HandleInput(position, leftPressed);
                }
                else if (videoTab)
                {
                    vsyncInput.HandleInput(position, leftPressed);
                    ambientOcclusionInput.HandleInput(position, leftPressed);
                    shadowQualityInput.HandleInput(position, leftPressed);
                    textureQualityInput.HandleInput(position, leftPressed);
                    antiAliasingInput.HandleInput(position, leftPressed);
                    fpsInput.HandleInput(position, leftPressed);
                }
                if (gameplayTab) clientUpsInput.HandleInput(position, leftPressed);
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
                    if (videoTab && displayPage && new Rectangle(55, 435, 240, 46).Contains(position))
                        displayPage = false;
                    else if (videoTab && !displayPage && new Rectangle(340, 520, 225, 36).Contains(position))
                        displayPage = true;
                    else if (videoTab && !displayPage && new Rectangle(340, 190, 55, 36).Contains(position))
                    {
                        GameSettings.Current.RenderDistance = Math.Max(WorldSettings.MinRenderDistance, GameSettings.Current.RenderDistance - 1);
                        GameSettings.Save();
                    }
                    else if (videoTab && !displayPage && new Rectangle(510, 190, 55, 36).Contains(position))
                    {
                        GameSettings.Current.RenderDistance = Math.Min(WorldSettings.MaxRenderDistance, GameSettings.Current.RenderDistance + 1);
                        GameSettings.Save();
                    }
                    else if (gameplayTab && new Rectangle(340, 250, 55, 36).Contains(position))
                    {
                        GameSettings.Current.UpdateDistance = Math.Max(WorldSettings.MinRenderDistance, GameSettings.Current.UpdateDistance - 1);
                        GameSettings.Save();
                    }
                    else if (gameplayTab && new Rectangle(510, 250, 55, 36).Contains(position))
                    {
                        GameSettings.Current.UpdateDistance = Math.Min(WorldSettings.MaxRenderDistance, GameSettings.Current.UpdateDistance + 1);
                        GameSettings.Save();
                    }
                    if (controlsTab)
                        for (int index = 0; index < Actions.Length; index++)
                            if (BindingBounds(index).Contains(position)) bindingAction = Actions[index].Action;
                    if (new Rectangle(55, 620, 240, 46).Contains(position))
                    {
                        GameSettings.Current.MouseSensitivity = GameSettings.DefaultSensitivity;
                        GameSettings.Current.RenderDistance = WorldSettings.MinRenderDistance;
                        GameSettings.Current.UpdateDistance = GameSettings.DefaultUpdateDistance;
                        GameSettings.Current.ResolutionWidth = 1920;
                        GameSettings.Current.ResolutionHeight = 1080;
                        GameSettings.Current.WindowMode = WindowMode.Windowed;
                        GameSettings.Current.GraphicsDevice = "";
                        resolutionInput.SelectValue("1920x1080");
                        windowModeInput.SelectValue("Windowed");
                        gpuInput.SelectValue("Automatic");
                        ApplyDisplay();
                        GameSettings.Current.MaxClientUps = GameSettings.DefaultMaxClientUps;
                        GameSettings.Current.MaxFps = GameSettings.DefaultMaxFps;
                        GameSettings.Current.ShadowQuality = ShadowQualityLevel.High;
                        GameSettings.Current.TextureQuality = TextureQualityLevel.High;
                        GameSettings.Current.AntiAliasingSamples = 0;
                        Game.ApplyAntiAliasing(0);
                        ambientOcclusionInput.Value = true;
                        vsyncInput.Value = true;
                        shadowQualityInput.SelectValue("High");
                        textureQualityInput.SelectValue("High");
                        antiAliasingInput.SelectValue("Off");
                        clientUpsInput.SelectValue(GameSettings.Current.MaxClientUps.ToString());
                        fpsInput.SelectValue(GameSettings.Current.MaxFps.ToString());
                        foreach (var binding in InputManager.DefaultBindings())
                            InputManager.Bindings[binding.Key] = binding.Value;
                        GameSettings.Save();
                    }
                    if (new Rectangle(325, 620, 240, 46).Contains(position))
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
            else if (settingsTabs.SelectedIndex == 1 && displayPage)
            {
                DrawText("Resolution", new Vector2(55, 200), Color.White);
                resolutionInput.Draw(spriteBatch);
                if (GameSettings.Current.WindowMode == WindowMode.Borderless)
                    DrawText("Borderless uses desktop resolution", new Vector2(55, 235), Color.LightGray);
                DrawText("Window mode", new Vector2(55, 260), Color.White);
                windowModeInput.Draw(spriteBatch);
                DrawText("GPU (restart)", new Vector2(55, 320), Color.White);
                gpuInput.Draw(spriteBatch);
                string renderer = activeRenderer;
                while (renderer.Length > 0 && font.MeasureString("Active: " + renderer).X > 510)
                    renderer = renderer[..^1];
                DrawText("Active: " + renderer, new Vector2(55, 382), Color.LightGray);
                if (displayError != null) DrawText(displayError, new Vector2(55, 410), Color.IndianRed);
                DrawButton(new Rectangle(55, 435, 240, 46), "Video settings");
            }
            else if (settingsTabs.SelectedIndex == 1)
            {
                DrawText("Render distance", new Vector2(55, 200), Color.White);
                DrawButton(new Rectangle(340, 190, 55, 36), "-");
                DrawCentered(GameSettings.Current.RenderDistance.ToString(), new Rectangle(400, 190, 105, 36), Color.White);
                DrawButton(new Rectangle(510, 190, 55, 36), "+");
                DrawText("VSync", new Vector2(55, 265), Color.White);
                vsyncInput.Draw(spriteBatch);
                DrawText("Anti-aliasing", new Vector2(55, 310), Color.White);
                antiAliasingInput.Draw(spriteBatch);
                DrawText("Shadow quality", new Vector2(55, 360), Color.White);
                shadowQualityInput.Draw(spriteBatch);
                DrawText("Texture quality", new Vector2(55, 420), Color.White);
                textureQualityInput.Draw(spriteBatch);
                DrawText("Ambient occlusion", new Vector2(55, 480), Color.White);
                ambientOcclusionInput.Draw(spriteBatch);
                DrawText("Display", new Vector2(55, 530), Color.White);
                DrawButton(new Rectangle(340, 520, 225, 36), "Display...");
                DrawText("Max FPS", new Vector2(55, 570), Color.White);
                fpsInput.Draw(spriteBatch);
            }

            else if (settingsTabs.SelectedIndex == 2)
            {
                DrawText("Max client UPS", new Vector2(55, 200), Color.White);
                clientUpsInput.Draw(spriteBatch);
                DrawText("Update distance", new Vector2(55, 260), Color.White);
                DrawButton(new Rectangle(340, 250, 55, 36), "-");
                DrawCentered(GameSettings.Current.UpdateDistance.ToString(), new Rectangle(400, 250, 105, 36), Color.White);
                DrawButton(new Rectangle(510, 250, 55, 36), "+");
            }
            DrawButton(new Rectangle(55, 620, 240, 46), "Reset defaults");
            DrawButton(new Rectangle(325, 620, 240, 46), "Back");
            if (GameSettings.LastError != null) DrawText(GameSettings.LastError, new Vector2(55, 674), Color.IndianRed);
        }
        else
        {
            DrawCentered("PAUSED", new Rectangle(0, 155, Width, 50), Color.White);
            DrawButton(new Rectangle(110, 245, 400, 55), "Resume");
            DrawButton(new Rectangle(110, 315, 400, 55), "Settings");
        }
        spriteBatch.End();
    }

    private bool ApplyDisplay()
    {
        try
        {
            Game.ApplyDisplaySettings();
            displayError = null;
            GameSettings.Save();
            return true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or
            Microsoft.Xna.Framework.Graphics.NoSuitableGraphicsDeviceException)
        {
            displayError = "Could not apply display mode";
            Console.Error.WriteLine($"{displayError}: {exception.Message}");
            return false;
        }
    }

    private void RestoreDisplay()
    {
        try { Game.ApplyDisplaySettings(); }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or
            Microsoft.Xna.Framework.Graphics.NoSuitableGraphicsDeviceException)
        {
            displayError = "Could not restore display mode";
            Console.Error.WriteLine($"{displayError}: {exception.Message}");
        }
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