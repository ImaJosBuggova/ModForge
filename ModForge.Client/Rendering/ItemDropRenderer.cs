using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Entities;
using ModForge.Client.Scenes;
using ModForge.Core.Network;

namespace ModForge.Client.Rendering;

public sealed class ItemDropRenderer(GameScene scene, ItemDropTracker tracker) : GameObject(scene)
{
    private static Matrix Pose(ItemDropStateData drop, GameTime gameTime)
    {
        float phase = (float)(gameTime.TotalGameTime.TotalSeconds % (Math.PI * 2)) + (drop.Id % 31) * 0.2f;
        var position = new Vector3(drop.PositionX, drop.PositionY + MathF.Sin(phase * 2) * 0.02f, drop.PositionZ);
        return Matrix.CreateRotationY(phase) * Matrix.CreateTranslation(position);
    }

    public void DrawShadow(Effect effect, GameTime gameTime)
    {
        foreach (var drop in tracker.Drops)
        {
            ModLoader.TryGetItem(drop.ItemId, out var item);
            scene.ItemRenderer.DrawDroppedShadow(item, Pose(drop, gameTime), effect);
        }
    }

    public override void Draw(GameTime gameTime)
    {
        if (tracker.Count == 0) return;
        var depth = GraphicsDevice.DepthStencilState;
        var blend = GraphicsDevice.BlendState;
        var rasterizer = GraphicsDevice.RasterizerState;
        try
        {
            GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            GraphicsDevice.BlendState = BlendState.Opaque;
            GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
            foreach (var drop in tracker.Drops)
            {
                ModLoader.TryGetItem(drop.ItemId, out var item);
                scene.ItemRenderer.DrawDropped(item, Pose(drop, gameTime), scene.Camera.View, scene.Camera.Projection);
            }
        }
        finally
        {
            GraphicsDevice.DepthStencilState = depth;
            GraphicsDevice.BlendState = blend;
            GraphicsDevice.RasterizerState = rasterizer;
        }
    }
}
