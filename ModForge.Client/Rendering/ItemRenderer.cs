using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System.Linq;
using ModForge.Client.Blocks;
using ModForge.Client.Items;
using ModForge.Client.Scenes;
using ModForge.Client.World;
using ModForge.Core;

namespace ModForge.Client.Rendering;

// Draws items as 3D models (held items, block icons) using the item's own model or block texture.
public sealed class ItemRenderer(GameScene scene) : IDisposable
{
    private const int IconSize = 128;
    private const float DropSize = 0.22f;
    // Triangle start index and shade of each cube face (front, back, left, right, top, bottom).
    private static readonly (int Start, float Shade)[] Faces = [(0, 0.8f), (6, 0.6f), (12, 0.65f), (18, 0.6f), (24, 1f), (30, 0.5f)];

    private readonly Dictionary<Type, Texture2D> blockTextures = new();
    private readonly Dictionary<Type, Block> blockModels = new();
    private readonly HashSet<Texture2D> fallbackTextures = new();
    private readonly Dictionary<string, RenderTarget2D> icons = new();
    private BlockModelRenderer model;
    private BasicEffect effect;
    private AlphaTestEffect cutoutEffect;
    private Texture2D shadowWhite;
    private ChunkMesh.TerrainVertex[] litVertices = [];
    private static readonly Vector3[] ShadowCube =
    [
        new(-0.5f,-0.5f,-0.5f), new(0.5f,-0.5f,-0.5f), new(0.5f,0.5f,-0.5f), new(-0.5f,0.5f,-0.5f),
        new(-0.5f,-0.5f,0.5f), new(0.5f,-0.5f,0.5f), new(0.5f,0.5f,0.5f), new(-0.5f,0.5f,0.5f)
    ];
    private static readonly int[] ShadowIndices =
    [
        0,1,2, 0,2,3, 5,4,7, 5,7,6, 4,0,3, 4,3,7,
        1,5,6, 1,6,2, 3,2,6, 3,6,7, 4,5,1, 4,1,0
    ];

    private void EnsureCreated()
    {
        var device = scene.GraphicsDevice;
        model ??= new BlockModelRenderer(device);
        effect ??= new BasicEffect(device) { LightingEnabled = false };
        cutoutEffect ??= new AlphaTestEffect(device) { AlphaFunction = CompareFunction.Greater, ReferenceAlpha = 128 };
    }

    public Texture2D GetIcon(Item item)
    {
        if (item == null) return null;
        if (icons.TryGetValue(item.Id, out var icon)) return icon;
        if (item.BlockType == null && (item.Model == null || item.Model.Count == 0)) return null;
        var device = scene.GraphicsDevice;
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
            device.DepthStencilState = DepthStencilState.Default;
            device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Transparent, 1, 0);
            device.RasterizerState = RasterizerState.CullCounterClockwise;
            device.BlendState = BlendState.Opaque;
            var view = Matrix.CreateLookAt(new Vector3(1, 0.85f, 1) * 3, Vector3.Zero, Vector3.Up);
            if (item.BlockType != null)
                DrawBlock(item.BlockType, Matrix.Identity, view, Matrix.CreateOrthographic(1.9f, 1.9f, 0.1f, 20f), Color.White, Vector3.One);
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
                    effect.TextureEnabled = part.Texture != null;
                    effect.Texture = part.Texture;
                    effect.World = Matrix.CreateScale(part.Scale) * Matrix.CreateRotationZ(part.RotationZ) *
                        Matrix.CreateTranslation(part.Offset - center);
                    foreach (var (start, shade) in Faces)
                    {
                        var color = part.Color.ToVector3() * shade;
                        if (part.Texture != null)
                        {
                            cutoutEffect.World = effect.World;
                            cutoutEffect.View = effect.View;
                            cutoutEffect.Projection = effect.Projection;
                            cutoutEffect.DiffuseColor = color;
                            cutoutEffect.Texture = part.Texture;
                            model.DrawRange(cutoutEffect, start, 2);
                        }
                        else
                        {
                            effect.DiffuseColor = color;
                            model.DrawRange(effect, start, 2);
                        }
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

    internal void InvalidateIconsAfterDeviceReset()
    {
        foreach (var icon in icons.Values) icon.Dispose();
        icons.Clear();
    }

    internal void RefreshTextureQuality()
    {
        foreach (var icon in icons.Values) icon.Dispose();
        icons.Clear();
        foreach (var texture in fallbackTextures) texture.Dispose();
        fallbackTextures.Clear();
        blockTextures.Clear();
        foreach (var block in blockModels.Values) block.Dispose();
        blockModels.Clear();
    }

    // pose is applied in the item's space (grip at origin); scale sizes the whole model.
    public void DrawHeld(Item item, Matrix pose, float scale, Matrix view, Matrix projection, Color tint,
        bool firstPerson = false)
    {
        EnsureCreated();
        var scaled = item.HeldRotation * Matrix.CreateScale(scale) * pose;
        var toWorld = firstPerson ? Matrix.Invert(scene.Camera.View) : Matrix.Identity;
        var sample = scene.LightSampleAt(Color.White, firstPerson ? scene.Camera.Position : pose.Translation);
        if (item.BlockType != null)
        {
            DrawBlock(item.BlockType, Matrix.CreateScale(0.5f) * Matrix.CreateTranslation(0, 0.25f, 0) * scaled,
                view, projection, tint, sample.Illumination.ToVector3(), sample, toWorld);
            return;
        }
        effect.TextureEnabled = false;
        effect.View = view;
        effect.Projection = projection;
        foreach (var part in item.Model)
        {
            var world = Matrix.CreateScale(part.Scale) * Matrix.CreateRotationZ(part.RotationZ) *
                Matrix.CreateTranslation(part.Offset) * scaled;
            if (scene.SunShadows != null)
                DrawLitCube(world, view, projection, part.Color.ToVector3() * tint.ToVector3(), sample, toWorld, part.Texture);
            else
            {
                var color = part.Color.ToVector3() * tint.ToVector3() * sample.Illumination.ToVector3();
                if (part.Texture != null)
                {
                    if (part.Texture != null)
                    {
                        cutoutEffect.World = world;
                        cutoutEffect.View = view;
                        cutoutEffect.Projection = projection;
                        cutoutEffect.Texture = part.Texture;
                    }
                    cutoutEffect.DiffuseColor = color;
                    model.Draw(cutoutEffect);
                }
                else
                {
                    effect.World = world;
                    effect.TextureEnabled = false;
                    effect.DiffuseColor = color;
                    model.Draw(effect);
                }
            }
        }
    }

    public void DrawDropped(Item item, Matrix pose, Matrix view, Matrix projection)
    {
        EnsureCreated();
        var sample = scene.LightSampleAt(Color.White, pose.Translation);
        if (item?.BlockType != null)
        {
            DrawBlock(item.BlockType, Matrix.CreateScale(DropSize) * pose,
                view, projection, Color.White, sample.Illumination.ToVector3(), sample, Matrix.Identity);
            return;
        }

        var parts = item?.Model;
        if (parts == null || parts.Count == 0)
        {
            effect.TextureEnabled = false;
            effect.World = Matrix.CreateScale(DropSize) * pose;
            effect.View = view;
            effect.Projection = projection;
            foreach (var (start, shade) in Faces)
            {
                effect.DiffuseColor = Color.Gray.ToVector3() * shade * sample.Illumination.ToVector3();
                model.DrawRange(effect, start, 2);
            }
            return;
        }

        var transformToWorld = DropModelTransform(item) * pose;
        effect.TextureEnabled = false;
        effect.View = view;
        effect.Projection = projection;
        foreach (var part in parts)
        {
            var world = Matrix.CreateScale(part.Scale) * Matrix.CreateRotationZ(part.RotationZ) *
                Matrix.CreateTranslation(part.Offset) * transformToWorld;
            if (scene.SunShadows != null)
            {
                DrawLitCube(world, view, projection, part.Color.ToVector3(), sample, Matrix.Identity, part.Texture);
                continue;
            }
            effect.World = world;
            effect.TextureEnabled = false;
            cutoutEffect.World = world;
            cutoutEffect.View = view;
            cutoutEffect.Projection = projection;
            cutoutEffect.Texture = part.Texture;
            foreach (var (start, shade) in Faces)
            {
                var color = part.Color.ToVector3() * shade * sample.Illumination.ToVector3();
                if (part.Texture != null)
                {
                    cutoutEffect.DiffuseColor = color;
                    model.DrawRange(cutoutEffect, start, 2);
                }
                else
                {
                    effect.DiffuseColor = color;
                    model.DrawRange(effect, start, 2);
                }
            }
        }
    }

    public void DrawDroppedShadow(Item item, Matrix pose, Effect shadow)
    {
        if (item?.BlockType != null && GetBlockModel(item.BlockType) is { } block &&
            block is IChunkBatchedBlock textured)
        {
            var world = Matrix.CreateScale(DropSize) * pose;
            foreach (var (texture, geometry) in BlockGeometry(block, textured))
            {
                shadow.Parameters["BlockTexture"].SetValue(texture);
                shadow.Parameters["Cutout"].SetValue(UsesCutout(block) ? 1f : 0f);
                var transformed = new VertexPositionColorTexture[geometry.Length];
                for (int i = 0; i < geometry.Length; i++)
                    transformed[i] = new(Vector3.Transform(geometry[i].Position, world), Color.White, geometry[i].TextureCoordinate);
                foreach (var pass in shadow.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    scene.GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleList, transformed, 0, transformed.Length / 3);
                }
            }
            return;
        }
        shadow.Parameters["BlockTexture"].SetValue(WhiteTexture());
        shadow.Parameters["Cutout"].SetValue(0f);
        var vertices = new VertexPositionColorTexture[ShadowIndices.Length];
        var parts = item?.BlockType == null ? item?.Model : null;
        if (parts == null || parts.Count == 0)
        {
            DrawShadowCube(Matrix.CreateScale(DropSize) * pose);
            return;
        }
        var modelTransform = DropModelTransform(item) * pose;
        foreach (var part in parts)
        {
            var world = Matrix.CreateScale(part.Scale) * Matrix.CreateRotationZ(part.RotationZ) *
                Matrix.CreateTranslation(part.Offset) * modelTransform;
            if (part.Texture == null)
            {
                shadow.Parameters["BlockTexture"].SetValue(WhiteTexture());
                shadow.Parameters["Cutout"].SetValue(0f);
                DrawShadowCube(world);
            }
            else
            {
                shadow.Parameters["BlockTexture"].SetValue(part.Texture);
                shadow.Parameters["Cutout"].SetValue(1f);
                foreach (var face in ChunkMesh.BlockFaces)
                {
                    for (int i = 0; i < face.Length; i++)
                        vertices[i] = new VertexPositionColorTexture(Vector3.Transform(face[i].Position, world),
                            Color.White, face[i].TextureCoordinate);
                    foreach (var pass in shadow.CurrentTechnique.Passes)
                    {
                        pass.Apply();
                        scene.GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleList, vertices, 0, face.Length / 3);
                    }
                }
            }
        }

        void DrawShadowCube(Matrix world)
        {
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = new VertexPositionColorTexture(Vector3.Transform(ShadowCube[ShadowIndices[i]], world),
                    Color.White, Vector2.Zero);
            foreach (var pass in shadow.CurrentTechnique.Passes)
            {
                pass.Apply();
                scene.GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleList, vertices, 0, vertices.Length / 3);
            }
        }
    }

    private static Matrix DropModelTransform(Item item)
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
        var extent = max - min;
        float size = Math.Max(0.01f, Math.Max(extent.X, Math.Max(extent.Y, extent.Z)));
        return Matrix.CreateTranslation(-(min + max) * 0.5f) * Matrix.CreateScale(DropSize / size);
    }
    private void DrawBlock(Type type, Matrix world, Matrix view, Matrix projection, Color tint, Vector3 light,
        ClientLighting.Sample? sample = null, Matrix toWorld = default)
    {
        var block = GetBlockModel(type);
        if (block is not IChunkBatchedBlock textured)
        {
            effect.TextureEnabled = true;
            effect.Texture = GetBlockTexture(type);
            effect.World = world;
            effect.View = view;
            effect.Projection = projection;
            foreach (var (start, shade) in Faces)
            {
                effect.DiffuseColor = tint.ToVector3() * shade * light;
                model.DrawRange(effect, start, 2);
            }
            return;
        }
        var device = scene.GraphicsDevice;
        var rasterizer = device.RasterizerState;
        var blend = device.BlendState;
        var sampler = device.SamplerStates[0];
        try
        {
            device.SamplerStates[0] = SamplerState.PointClamp;
            bool cutout = UsesCutout(block);
            if (cutout) device.RasterizerState = RasterizerState.CullNone;
            if (block.IsTransparent && !cutout) device.BlendState = BlendState.AlphaBlend;
            Vector3 color = block.ChunkTint.ToVector3() * tint.ToVector3() * light;
            foreach (var (texture, geometry) in BlockGeometry(block, textured))
            {
                if (sample.HasValue && scene.SunShadows != null && (!block.IsTransparent || cutout))
                {
                    DrawLitGeometry(geometry, texture, world, view, projection,
                        block.ChunkTint.ToVector3() * tint.ToVector3(), sample.Value, toWorld, cutout);
                    continue;
                }
                Effect active;
                if (cutout)
                {
                    cutoutEffect.World = world;
                    cutoutEffect.View = view;
                    cutoutEffect.Projection = projection;
                    cutoutEffect.DiffuseColor = color;
                    cutoutEffect.Texture = texture;
                    active = cutoutEffect;
                }

                else
                {
                    effect.TextureEnabled = true;
                    effect.Texture = texture;
                    effect.World = world;
                    effect.View = view;
                    effect.Projection = projection;
                    effect.DiffuseColor = color;
                    effect.Alpha = block.IsTransparent ? 0.65f : 1f;
                    active = effect;
                }
                foreach (var pass in active.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    device.DrawUserPrimitives(PrimitiveType.TriangleList, geometry, 0, geometry.Length / 3);
                }
            }
        }
        finally
        {
            effect.Alpha = 1f;
            device.RasterizerState = rasterizer;
            device.BlendState = blend;
            device.SamplerStates[0] = sampler;
        }
    }

    private Texture2D WhiteTexture()
    {
        if (shadowWhite == null)
        {
            shadowWhite = new Texture2D(scene.GraphicsDevice, 1, 1);
            shadowWhite.SetData([Color.White]);
        }
        return shadowWhite;
    }

    private void DrawLitCube(Matrix world, Matrix view, Matrix projection, Vector3 color,
        ClientLighting.Sample sample, Matrix toWorld, Texture2D texture)
    {
        bool cutout = texture != null;
        texture ??= WhiteTexture();
        foreach (var geometry in ChunkMesh.BlockFaces)
            DrawLitGeometry(geometry, texture, world, view, projection, color, sample, toWorld, cutout);
    }

    private void DrawLitGeometry(VertexPositionTexture[] geometry, Texture2D texture, Matrix world,
        Matrix view, Matrix projection, Vector3 tint, ClientLighting.Sample sample, Matrix toWorld, bool cutout)
    {
        var active = scene.SunShadows.ColorEffect();
        active.Parameters["TerrainLighting"].SetValue(0f);
        active.Parameters["TerrainTransparency"].SetValue(0f);
        var viewProjection = active.Parameters["ViewProjection"];
        var previousProjection = viewProjection.GetValueMatrix();
        var transform = world * toWorld;
        var color = new Color(tint * sample.Illumination.ToVector3());
        var lightPosition = new Vector4(sample.SourcePosition, sample.SourceRadius);
        var lightColor = new Vector4(sample.SourceColor, sample.SkyVisibility);
        if (litVertices.Length < geometry.Length) litVertices = new ChunkMesh.TerrainVertex[geometry.Length];
        for (int i = 0; i < geometry.Length; i++)
            litVertices[i] = new ChunkMesh.TerrainVertex(Vector3.Transform(geometry[i].Position, transform),
                color, geometry[i].TextureCoordinate, lightPosition, lightColor);
        try
        {
            viewProjection.SetValue(Matrix.Invert(toWorld) * view * projection);
            active.Parameters["BlockTexture"].SetValue(texture);
            active.Parameters["Cutout"].SetValue(cutout ? 1f : 0f);
            NormalMaps.Bind(active, texture);
            SpecularMaps.Bind(active, texture);
            foreach (var pass in active.CurrentTechnique.Passes)
            {
                pass.Apply();
                scene.GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleList, litVertices, 0, geometry.Length / 3);
            }
        }
        finally
        {
            viewProjection.SetValue(previousProjection);
        }
    }

    private static bool UsesCutout(Block block) =>
        block.IsCutout || block is ICustomChunkBlock || block is ICrossedPlantBlock;

    private IEnumerable<(Texture2D texture, VertexPositionTexture[] geometry)> BlockGeometry(Block block, IChunkBatchedBlock textured)
    {
        if (block is ICustomChunkBlock custom)
        {
            var vertices = custom.GetChunkVertices().ToArray();
            if (vertices.Length == 0 || vertices.Length % 3 != 0)
                throw new InvalidOperationException($"Invalid chunk geometry for {block.GetType().FullName}.");
            yield return (textured.GetChunkTexture(), vertices);
        }
        else if (block is ICrossedPlantBlock)
            yield return (textured.GetChunkTexture(), ChunkMesh.PlantVertices);
        else
            for (int face = 0; face < ChunkMesh.BlockFaces.Length; face++)
            {
                var geometry = ChunkMesh.BlockFaces[face];
                if (block.IsFluid)
                {
                    geometry = (VertexPositionTexture[])geometry.Clone();
                    float height = block is IFluidBlock fluid
                        ? FluidFlow.SurfaceHeight(fluid.FlowLevel, fluid.MaxFlowLevel) : 0.875f;
                    for (int i = 0; i < geometry.Length; i++)
                        if (geometry[i].Position.Y > 0) geometry[i].Position.Y = height - 0.5f;
                }
                yield return (textured.GetChunkTexture(face), geometry);
            }
    }

    private Block GetBlockModel(Type type)
    {
        if (blockModels.TryGetValue(type, out var block)) return block;
        try
        {
            block = Activator.CreateInstance(type, scene) as Block;
            if (block != null) blockModels.Add(type, block);
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Failed to load block model for {type.FullName}: {exception.Message}");
        }
        return block;
    }

    private Texture2D GetBlockTexture(Type type)
    {
        if (blockTextures.TryGetValue(type, out var texture) && !texture.IsDisposed) return texture;
        try
        {
            if (GetBlockModel(type) is IChunkBatchedBlock batched)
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
        shadowWhite?.Dispose();
        model?.Dispose();
        effect?.Dispose();
        cutoutEffect?.Dispose();
    }
}
