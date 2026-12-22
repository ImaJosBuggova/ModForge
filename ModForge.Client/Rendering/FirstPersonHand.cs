using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Scenes;

namespace ModForge.Client.Rendering;

public sealed class FirstPersonHand(GameScene scene) : DrawableGameComponent(scene.Game)
{
    private const float SwingDuration = 0.3f;
    private static readonly float[] FaceShades = [0.8f, 0.6f, 0.65f, 0.6f, 1f, 0.5f];
    private float swingRemaining;
    private BlockModelRenderer handModel;
    private BasicEffect handEffect;

    public void Swing() => swingRemaining = SwingDuration;

    public override void Update(GameTime gameTime)
    {
        swingRemaining = Math.Max(0, swingRemaining - (float)gameTime.ElapsedGameTime.TotalSeconds);
    }

    public override void Draw(GameTime gameTime)
    {
        if (!scene.HasInitialState || scene.Player.IsDead || scene.IsPaused || scene.Inventory.Own == null) return;
        var item = scene.PlayerHUD.SelectedItem;

        float aspect = GraphicsDevice.Viewport.AspectRatio;
        float swing = MathF.Sin(MathHelper.Pi * (1 - swingRemaining / SwingDuration));
        var pose = HeldPose(aspect, swing, item != null);
        var projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(45), aspect, 0.1f, 10f);
        var depth = GraphicsDevice.DepthStencilState;
        var rasterizer = GraphicsDevice.RasterizerState;
        var blend = GraphicsDevice.BlendState;
        try
        {
            GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            GraphicsDevice.Clear(ClearOptions.DepthBuffer, Color.Transparent, 1, 0);
            GraphicsDevice.RasterizerState = RasterizerState.CullNone;
            GraphicsDevice.BlendState = BlendState.Opaque;
            if (item != null)
                scene.ItemRenderer.DrawHeld(item, pose, 1.6f, Matrix.Identity, projection, Color.White, firstPerson: true);
            else
                DrawEmptyHand(pose, projection);
        }
        finally
        {
            GraphicsDevice.DepthStencilState = depth;
            GraphicsDevice.RasterizerState = rasterizer;
            GraphicsDevice.BlendState = blend;
        }
    }

    private static Matrix HeldPose(float aspect, float swing, bool hasItem) =>
        Matrix.CreateRotationX(-0.45f - swing * 1.2f) *
        Matrix.CreateRotationZ(-0.25f) *
        Matrix.CreateTranslation(0.36f * aspect, (hasItem ? -0.75f : -0.55f) - swing * 0.1f, -1.3f - swing * 0.1f);

    private void DrawEmptyHand(Matrix pose, Matrix projection)
    {
        handModel ??= new BlockModelRenderer(GraphicsDevice);
        handEffect ??= new BasicEffect(GraphicsDevice) { LightingEnabled = false, TextureEnabled = false };
        handEffect.View = Matrix.Identity;
        handEffect.Projection = projection;
        var light = scene.LightAt(Color.White, scene.Camera.Position).ToVector3();
        DrawPart(new Vector3(0.26f, 0.64f, 0.3f), new Vector3(0, -0.44f, 0), Color.SteelBlue, pose, light);
        DrawPart(new Vector3(0.24f, 0.32f, 0.28f), new Vector3(0, 0.04f, 0), Color.Tan, pose, light);
    }

    private void DrawPart(Vector3 scale, Vector3 offset, Color color, Matrix pose, Vector3 light)
    {
        handEffect.World = Matrix.CreateScale(scale) * Matrix.CreateTranslation(offset) * pose;
        for (int face = 0; face < FaceShades.Length; face++)
        {
            handEffect.DiffuseColor = color.ToVector3() * FaceShades[face] * light;
            handModel.DrawRange(handEffect, face * 6, 2);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            handModel?.Dispose();
            handEffect?.Dispose();
        }
        base.Dispose(disposing);
    }
}
