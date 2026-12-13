using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Scenes;
using ModForge.Core.Network;

namespace ModForge.Client.Rendering;

public sealed class FirstPersonHand(GameScene scene) : DrawableGameComponent(scene.Game)
{
    private const float SwingDuration = 0.3f;
    private BlockModelRenderer model;
    private BasicEffect effect;
    private float swingRemaining;

    public void Swing() => swingRemaining = SwingDuration;

    protected override void LoadContent()
    {
        model = new BlockModelRenderer(GraphicsDevice);
        effect = new BasicEffect(GraphicsDevice) { LightingEnabled = false, TextureEnabled = false };
    }

    public override void Update(GameTime gameTime)
    {
        swingRemaining = Math.Max(0, swingRemaining - (float)gameTime.ElapsedGameTime.TotalSeconds);
    }

    public override void Draw(GameTime gameTime)
    {
        if (!scene.HasInitialState || scene.Player.IsDead || scene.IsPaused || scene.Inventory.Own == null) return;
        string held = scene.Inventory.Own.Slots[scene.PlayerHUD.SelectedSlot]?.ItemId;
        if (held != null && held != CombatProtocol.Sword && held != CombatProtocol.Bow) return;

        float aspect = GraphicsDevice.Viewport.AspectRatio;
        float swing = MathF.Sin(MathHelper.Pi * (1 - swingRemaining / SwingDuration));
        var pose = Matrix.CreateRotationX(-0.45f + swing * 0.75f) *
            Matrix.CreateRotationZ(-0.25f - swing * 0.2f) *
            Matrix.CreateTranslation(0.36f * aspect, -0.43f + swing * 0.08f, -1.3f);
        effect.View = Matrix.Identity;
        effect.Projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(45), aspect, 0.1f, 10f);
        var depth = GraphicsDevice.DepthStencilState;
        var rasterizer = GraphicsDevice.RasterizerState;
        var blend = GraphicsDevice.BlendState;
        try
        {
            GraphicsDevice.Clear(ClearOptions.DepthBuffer, Color.Transparent, 1, 0);
            GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            GraphicsDevice.RasterizerState = RasterizerState.CullNone;
            GraphicsDevice.BlendState = BlendState.Opaque;
            DrawPart(new Vector3(0.27f, 0.43f, 0.27f), new Vector3(0, -0.35f, 0), new Color(65, 120, 157), pose);
            DrawPart(new Vector3(0.25f, 0.43f, 0.25f), new Vector3(0, 0.07f, 0), new Color(218, 172, 137), pose);
            if (held == CombatProtocol.Sword)
            {
                DrawPart(new Vector3(0.1f, 0.35f, 0.1f), new Vector3(0, 0.32f, -0.06f), new Color(99, 69, 45), pose);
                DrawPart(new Vector3(0.36f, 0.08f, 0.12f), new Vector3(0, 0.49f, -0.06f), new Color(102, 110, 117), pose);
                DrawPart(new Vector3(0.16f, 0.65f, 0.08f), new Vector3(0, 0.84f, -0.06f), new Color(198, 208, 211), pose);
            }
            else if (held == CombatProtocol.Bow)
            {
                DrawPart(new Vector3(0.09f, 0.55f, 0.1f), new Vector3(0, 0.36f, -0.08f), new Color(139, 94, 55), pose);
                DrawPart(new Vector3(0.08f, 0.35f, 0.09f), new Vector3(-0.06f, 0.76f, -0.08f), new Color(139, 94, 55),
                    Matrix.CreateRotationZ(-0.3f) * pose);
                DrawPart(new Vector3(0.025f, 0.95f, 0.025f), new Vector3(-0.19f, 0.45f, -0.08f), new Color(220, 216, 199), pose);
            }
        }
        finally
        {
            GraphicsDevice.DepthStencilState = depth;
            GraphicsDevice.RasterizerState = rasterizer;
            GraphicsDevice.BlendState = blend;
        }
    }

    private void DrawPart(Vector3 scale, Vector3 position, Color color, Matrix pose)
    {
        effect.World = Matrix.CreateScale(scale) * Matrix.CreateTranslation(position) * pose;
        effect.DiffuseColor = color.ToVector3() * scene.WorldLight;
        model.Draw(effect);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            model?.Dispose();
            effect?.Dispose();
        }
        base.Dispose(disposing);
    }
}