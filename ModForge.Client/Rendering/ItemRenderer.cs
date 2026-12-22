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
    private readonly HashSet<Texture2D> fallbackTextures = new();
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
        if (item == null) return null;
        if (icons.TryGetValue(item.Id, out var icon)) return icon;
        if (item.BlockType == null && (item.Model == null || item.Model.Count == 0)) return null;
        var device = scene.GraphicsDevice;
        var texture = item.BlockType != null ? GetBlockTexture(item.BlockType) : null;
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
            if (item.BlockType != null)
                DrawCube(texture, Matrix.Identity, view, Matrix.CreateOrthographic(1.9f, 1.9f, 0.1f, 20f), Color.White, 1f);
            else
            {
                var min = new Vector3(float.MaxValue);
                var max = new Vector3(float.MinValue);
                foreach (var part in item.Model)
                {
                    var transform = Matrix.CreateScale(part.Scale) * Matrix.CreateRotationZ(part.RotationZ) *
                        Matrix.CreateTranslation(part.Offset);
                    for (int x = -1; x <= 1; x += 2)
                    for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                    {
                        var point = Vector3.Transform(new Vector3(x, y, z) * 0.5f, transform);
                        min = Vector3.Min(min, point);
                        max = Vector3.Max(max, point);
                    }
                }
                float size = Math.Max(0.1f, (max - min).Length() * 1.35f);
                var center = (min + max) * 0.5f;
                effect.TextureEnabled = false;
                effect.View = view;
                effect.Projection = Matrix.CreateOrthographic(size, size, 0.1f, 20f);
                foreach (var part in item.Model)
                {
                    effect.World = Matrix.CreateScale(part.Scale) * Matrix.CreateRotationZ(part.RotationZ) *
                        Matrix.CreateTranslation(part.Offset - center);
                    foreach (var (start, shade) in Faces)
                    {
                        effect.DiffuseColor = part.Color.ToVector3() * shade;
                        model.DrawRange(effect, start, 2);
                    }
                }
            }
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

    internal void RefreshTextureQuality()
    {
        foreach (var icon in icons.Values) icon.Dispose();
        icons.Clear();
        foreach (var texture in fallbackTextures) texture.Dispose();
        fallbackTextures.Clear();
        blockTextures.Clear();
    }

    // pose is applied in the item's space (grip at origin); scale sizes the whole model.
    public void DrawHeld(Item item, Matrix pose, float scale, Matrix view, Matrix projection, Color tint)
    {
        EnsureCreated();
        var scaled = item.HeldRotation * Matrix.CreateScale(scale) * pose;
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
            fallbackTextures.Add(texture);
        }
        return blockTextures[type] = texture;
    }

    public void Dispose()
    {
        RefreshTextureQuality();
        model?.Dispose();
        effect?.Dispose();
    }
}
