using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Blocks;
using ModForge.Client.Items;
using ModForge.Client.Scenes;

namespace ModForge.Client.Rendering;

// Draws items as 3D models (held items, block icons) using the item's own model or block texture.
public sealed class ItemRenderer(GameScene scene) : IDisposable
{
    private const int IconSize = 128;
    // Triangle start index and shade of each cube face (front, back, left, right, top, bottom).
    private static readonly (int Start, float Shade)[] Faces = [(0, 0.8f), (6, 0.6f), (12, 0.65f), (18, 0.6f), (24, 1f), (30, 0.5f)];

    private readonly Dictionary<Type, Texture2D> blockTextures = new();
    private readonly Dictionary<string, RenderTarget2D> icons = new();
    private BlockModelRenderer model;
    private BasicEffect effect;

    private void EnsureCreated()
    {
        var device = scene.GraphicsDevice;
        model ??= new BlockModelRenderer(device);
        effect ??= new BasicEffect(device) { LightingEnabled = false };
    }

    public Texture2D GetIcon(Item item)
    {
        if (item?.BlockType == null) return null;
        if (icons.TryGetValue(item.Id, out var icon)) return icon;
        var device = scene.GraphicsDevice;
        var texture = GetBlockTexture(item.BlockType);
        EnsureCreated();
        icon = new RenderTarget2D(device, IconSize, IconSize, false, SurfaceFormat.Color, DepthFormat.Depth16,
            0, RenderTargetUsage.PreserveContents);
        var previousTargets = device.GetRenderTargets();
        var depth = device.DepthStencilState;
        var rasterizer = device.RasterizerState;
        var blend = device.BlendState;
        try
        {
            device.SetRenderTarget(icon);
            device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Transparent, 1, 0);
            device.DepthStencilState = DepthStencilState.Default;
            device.RasterizerState = RasterizerState.CullCounterClockwise;
            device.BlendState = BlendState.Opaque;
            var view = Matrix.CreateLookAt(new Vector3(1, 0.85f, 1) * 3, Vector3.Zero, Vector3.Up);
            var projection = Matrix.CreateOrthographic(1.9f, 1.9f, 0.1f, 20f);
            DrawCube(texture, Matrix.Identity, view, projection, Color.White, 1f);
        }
        finally
        {
            device.SetRenderTargets(previousTargets);
            device.DepthStencilState = depth;
            device.RasterizerState = rasterizer;
            device.BlendState = blend;
        }
        icons[item.Id] = icon;
        return icon;
    }

    public void WarmIcons()
    {
        foreach (var item in ModLoader.Items) GetIcon(item);
    }

    // pose is applied in the item's space (grip at origin); scale sizes the whole model.
    public void DrawHeld(Item item, Matrix pose, float scale, Matrix view, Matrix projection, Color tint)
    {
        EnsureCreated();
        var scaled = Matrix.CreateScale(scale) * pose;
        if (item.BlockType != null)
        {
            DrawCube(GetBlockTexture(item.BlockType), Matrix.CreateScale(0.5f) * Matrix.CreateTranslation(0, 0.25f, 0) * scaled,
                view, projection, tint, scene.WorldLight);
            return;
        }
        effect.TextureEnabled = false;
        effect.View = view;
        effect.Projection = projection;
        foreach (var part in item.Model)
        {
            effect.World = Matrix.CreateScale(part.Scale) * Matrix.CreateRotationZ(part.RotationZ) *
                Matrix.CreateTranslation(part.Offset) * scaled;
            effect.DiffuseColor = part.Color.ToVector3() * tint.ToVector3() * scene.WorldLight;
            model.Draw(effect);
        }
    }

    private void DrawCube(Texture2D texture, Matrix world, Matrix view, Matrix projection, Color tint, float light)
    {
        effect.TextureEnabled = true;
        effect.Texture = texture;
        effect.World = world;
        effect.View = view;
        effect.Projection = projection;
        foreach (var (start, shade) in Faces)
        {
            effect.DiffuseColor = tint.ToVector3() * shade * light;
            model.DrawRange(effect, start, 2);
        }
    }

    private Texture2D GetBlockTexture(Type type)
    {
        if (blockTextures.TryGetValue(type, out var texture) && !texture.IsDisposed) return texture;
        try
        {
            if (Activator.CreateInstance(type, scene) is Block block && block is IChunkBatchedBlock batched)
                texture = batched.GetChunkTexture();
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Failed to load block texture for {type.FullName}: {exception.Message}");
        }
        if (texture == null)
        {
            texture = new Texture2D(scene.GraphicsDevice, 1, 1);
            texture.SetData(new[] { Color.Gray });
        }
        return blockTextures[type] = texture;
    }

    public void Dispose()
    {
        foreach (var icon in icons.Values) icon.Dispose();
        icons.Clear();
        model?.Dispose();
        effect?.Dispose();
    }
}
