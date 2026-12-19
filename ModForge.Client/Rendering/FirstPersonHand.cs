using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Scenes;

namespace ModForge.Client.Rendering;

public sealed class FirstPersonHand(GameScene scene) : DrawableGameComponent(scene.Game)
{
    private const float SwingDuration = 0.3f;
    private float swingRemaining;

    public void Swing() => swingRemaining = SwingDuration;

    public override void Update(GameTime gameTime)
    {
        swingRemaining = Math.Max(0, swingRemaining - (float)gameTime.ElapsedGameTime.TotalSeconds);
    }

    public override void Draw(GameTime gameTime)
    {
        if (!scene.HasInitialState || scene.Player.IsDead || scene.IsPaused || scene.Inventory.Own == null) return;
        var item = scene.PlayerHUD.SelectedItem;
        if (item == null) return;

        float aspect = GraphicsDevice.Viewport.AspectRatio;
        float swing = MathF.Sin(MathHelper.Pi * (1 - swingRemaining / SwingDuration));
        // The item tips forward and down during a swing.
        var pose = Matrix.CreateRotationX(-0.45f - swing * 1.2f) *
            Matrix.CreateRotationZ(-0.25f) *
            Matrix.CreateTranslation(0.36f * aspect, -0.43f - swing * 0.1f, -1.3f + swing * -0.1f);
        var projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(45), aspect, 0.1f, 10f);
        var depth = GraphicsDevice.DepthStencilState;
        var rasterizer = GraphicsDevice.RasterizerState;
        var blend = GraphicsDevice.BlendState;
        try
        {
            GraphicsDevice.Clear(ClearOptions.DepthBuffer, Color.Transparent, 1, 0);
            GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            GraphicsDevice.RasterizerState = RasterizerState.CullNone;
            GraphicsDevice.BlendState = BlendState.Opaque;
            scene.ItemRenderer.DrawHeld(item, pose, 1.6f, Matrix.Identity, projection, Color.White);
        }
        finally
        {
            GraphicsDevice.DepthStencilState = depth;
            GraphicsDevice.RasterizerState = rasterizer;
            GraphicsDevice.BlendState = blend;
        }
    }
}
