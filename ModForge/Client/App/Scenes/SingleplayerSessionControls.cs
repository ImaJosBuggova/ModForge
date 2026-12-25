using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.GUI;

namespace ModForge.Client.App.Scenes;

public class SingleplayerSessionControls : DrawableGameComponent
{
    private readonly ModForge game;
    private readonly SingleplayerSession session;
    private SpriteBatch batch;
    private SpriteFont font;
    private MouseState previousMouse;

    public SingleplayerSessionControls(ModForge game, SingleplayerSession session) : base(game)
    {
        this.game = game;
        this.session = session;
        UpdateOrder = int.MinValue;
        DrawOrder = 101;
    }

    protected override void LoadContent()
    {
        batch = new SpriteBatch(GraphicsDevice);
        font = game.Content.Load<SpriteFont>("Orbitron");
    }

    private float Scale => Math.Min(1f, Math.Min(GraphicsDevice.Viewport.Width / 620f, GraphicsDevice.Viewport.Height / 650f));
    private Rectangle ExitBounds => new((int)((GraphicsDevice.Viewport.Width - 620 * Scale) / 2 + 450 * Scale),
        (int)((GraphicsDevice.Viewport.Height - 650 * Scale) / 2 + 12 * Scale), (int)(145 * Scale), (int)(42 * Scale));

    public override void Update(GameTime gameTime)
    {
        if (!Client.IsConnected)
        {
            ExitWorld(session != null ? "Disconnected from local server." : "Disconnected from server.");
            return;
        }
        var mouse = Mouse.GetState();
        if (CanExit() && ExitBounds.Contains(mouse.Position) &&
            mouse.LeftButton == ButtonState.Released && previousMouse.LeftButton == ButtonState.Pressed)
        {
            ExitWorld();
            return;
        }
        previousMouse = mouse;
    }

    public override void Draw(GameTime gameTime)
    {
        if (!CanExit()) return;
        var bounds = ExitBounds;
        const string text = "Exit world";
        Vector2 size = font.MeasureString(text);
        float scale = Math.Min(Scale, Math.Min((bounds.Width - 16) / size.X, (bounds.Height - 8) / size.Y));
        batch.Begin();
        batch.Draw(Utils.BlankTexture(GraphicsDevice), bounds, bounds.Contains(Mouse.GetState().Position) ? new Color(81, 93, 98) : new Color(57, 65, 70));
        batch.DrawString(font, text, new Vector2(bounds.Center.X, bounds.Center.Y) - size * scale / 2, Color.White, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
        batch.End();
    }

    private bool CanExit() => game.Components.OfType<GameMenu>().Any(menu => menu.IsOpen) ||
        game.Components.OfType<GameScene>().Any(scene => scene.Player != null && scene.Player.IsDead);

    private void ExitWorld(string message = null)
    {
        foreach (var component in game.Components.OfType<GameComponent>())
        {
            component.Enabled = false;
            if (component is DrawableGameComponent drawable) drawable.Visible = false;
        }
        if (session != null)
        {
            session.Stop();
            game.Scene = new SingleplayerScene(game, message);
        }
        else
        {
            Client.Disconnect();
            game.Scene = new MultiplayerScene(game, message);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) batch?.Dispose();
        base.Dispose(disposing);
    }
}