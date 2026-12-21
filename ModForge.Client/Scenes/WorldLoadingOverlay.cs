using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.GUI;

namespace ModForge.Client.Scenes;

public sealed class WorldLoadingOverlay(GameScene scene) : GameObject(scene)
{
    private SpriteBatch batch;
    private SpriteFont font;

    public override void Initialize()
    {
        base.Initialize();
        DrawOrder = int.MaxValue;
    }

    protected override void LoadContent()
    {
        batch = new SpriteBatch(GraphicsDevice);
        font = Game.Content.Load<SpriteFont>("Orbitron");
    }

    public override void Draw(GameTime gameTime)
    {
        if (!scene.IsLoading) return;
        int width = Math.Min(500, GraphicsDevice.Viewport.Width - 40);
        int left = (GraphicsDevice.Viewport.Width - width) / 2;
        int top = GraphicsDevice.Viewport.Height / 2;
        int ready = scene.InitialChunksReady;
        var pixel = Utils.BlankTexture(GraphicsDevice);
        batch.Begin();
        batch.Draw(pixel, GraphicsDevice.Viewport.Bounds, GUITheme.Background);
        string title = "LOADING WORLD";
        string progress = $"Preparing nearby chunks: {ready}/{GameScene.InitialChunkCount}";
        batch.DrawString(font, title, new Vector2((GraphicsDevice.Viewport.Width - font.MeasureString(title).X) / 2, top - 75), Color.White);
        batch.DrawString(font, progress, new Vector2((GraphicsDevice.Viewport.Width - font.MeasureString(progress).X) / 2, top - 25), Color.White);
        batch.Draw(pixel, new Rectangle(left, top + 25, width, 16), new Color(40, 67, 78));
        batch.Draw(pixel, new Rectangle(left, top + 25, width * ready / GameScene.InitialChunkCount, 16), new Color(90, 190, 166));
        batch.End();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) batch?.Dispose();
        base.Dispose(disposing);
    }
}
