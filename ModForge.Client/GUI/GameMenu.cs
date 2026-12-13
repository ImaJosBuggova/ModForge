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
        previousKeyboard = Keyboard.GetState();
        previousMouse = Mouse.GetState();
    }

    public void ShowSettings()
    {
        IsOpen = true;
        showingSettings = true;
        bindingAction = null;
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
        if (inGame && (((GameScene)Parent).Chat?.BlocksGameplay == true ||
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
                var slider = new Rectangle(55, 132, 510, 30);
                if (leftPressed && slider.Contains(position)) draggingSensitivity = true;
                if (draggingSensitivity && mouse.LeftButton == ButtonState.Pressed)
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
                    if (new Rectangle(340, 520, 55, 36).Contains(position))
                    {
                        GameSettings.Current.RenderDistance = Math.Max(WorldSettings.MinRenderDistance, GameSettings.Current.RenderDistance - 1);
                        GameSettings.Save();
                    }
                    else if (new Rectangle(510, 520, 55, 36).Contains(position))
                    {
                        GameSettings.Current.RenderDistance = Math.Min(WorldSettings.MaxRenderDistance, GameSettings.Current.RenderDistance + 1);
                        GameSettings.Save();
                    }
                    for (int index = 0; index < Actions.Length; index++)
                        if (BindingBounds(index).Contains(position)) bindingAction = Actions[index].Action;
                    if (new Rectangle(55, 566, 240, 46).Contains(position))
                    {
                        GameSettings.Current.MouseSensitivity = GameSettings.DefaultSensitivity;
                        GameSettings.Current.RenderDistance = WorldSettings.MinRenderDistance;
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

    private static Rectangle BindingBounds(int index) => new(320, 202 + index * 46, 245, 36);

    public override void Draw(GameTime gameTime)
    {
        if (!IsOpen) return;
        var texture = Utils.BlankTexture(GraphicsDevice);
        spriteBatch.Begin();
        spriteBatch.Draw(texture, GraphicsDevice.Viewport.Bounds, Color.Black * 0.7f);
        spriteBatch.End();

        spriteBatch.Begin(transformMatrix: Matrix.CreateScale(Scale) * Matrix.CreateTranslation(Offset.X, Offset.Y, 0));
        spriteBatch.Draw(texture, new Rectangle(0, 0, Width, Height), new Color(31, 35, 40));
        spriteBatch.Draw(texture, new Rectangle(0, 0, Width, 5), new Color(90, 190, 166));
        if (showingSettings)
        {
            DrawText("SETTINGS", new Vector2(55, 38), Color.White);
            DrawText("Mouse sensitivity", new Vector2(55, 97), Color.White);
            DrawRight(GameSettings.Current.MouseSensitivity.ToString("0.0000"), 565, 97, Color.LightGray);
            var slider = new Rectangle(55, 143, 510, 7);
            spriteBatch.Draw(texture, slider, Color.DimGray);
            float fraction = (GameSettings.Current.MouseSensitivity - GameSettings.MinSensitivity) /
                (GameSettings.MaxSensitivity - GameSettings.MinSensitivity);
            spriteBatch.Draw(texture, new Rectangle(slider.X, slider.Y, (int)(slider.Width * fraction), slider.Height), new Color(90, 190, 166));
            spriteBatch.Draw(texture, new Rectangle(slider.X + (int)(slider.Width * fraction) - 5, 135, 10, 23), Color.White);
            for (int index = 0; index < Actions.Length; index++)
            {
                DrawText(Actions[index].Label, new Vector2(55, 210 + index * 46), Color.White);
                string text = bindingAction == Actions[index].Action ? "Press a key..." : BindingName(Actions[index].Action);
                DrawButton(BindingBounds(index), text);
            }
            DrawText("Render distance", new Vector2(55, 528), Color.White);
            DrawButton(new Rectangle(340, 520, 55, 36), "-");
            DrawCentered(GameSettings.Current.RenderDistance.ToString(), new Rectangle(400, 520, 105, 36), Color.White);
            DrawButton(new Rectangle(510, 520, 55, 36), "+");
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
        spriteBatch.Draw(Utils.BlankTexture(GraphicsDevice), bounds, hovered ? new Color(81, 93, 98) : new Color(57, 65, 70));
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