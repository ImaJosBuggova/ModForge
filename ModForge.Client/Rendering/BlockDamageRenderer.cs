using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;

namespace ModForge.Client.Rendering;

// Draws crack overlays on damaged blocks; more cracks appear as the block's health drops.
public sealed class BlockDamageRenderer(GameScene scene) : DrawableGameComponent(scene.Game)
{
    private const int Stages = 10;
    private const int Size = 16;
    private Texture2D[] cracks;
    private BlockModelRenderer model;
    private BasicEffect effect;
    private readonly Dictionary<(Texture2D texture, int stage), Texture2D> plantCracks = new();
    private static readonly VertexPositionTexture[] PlantQuads =
    [
        new(new(-0.5f,-0.5f,-0.5f), new(0,1)), new(new(0.5f,-0.5f,0.5f), new(1,1)),
        new(new(0.5f,0.5f,0.5f), new(1,0)), new(new(-0.5f,-0.5f,-0.5f), new(0,1)),
        new(new(0.5f,0.5f,0.5f), new(1,0)), new(new(-0.5f,0.5f,-0.5f), new(0,0)),
        new(new(-0.5f,-0.5f,0.5f), new(0,1)), new(new(0.5f,-0.5f,-0.5f), new(1,1)),
        new(new(0.5f,0.5f,-0.5f), new(1,0)), new(new(-0.5f,-0.5f,0.5f), new(0,1)),
        new(new(0.5f,0.5f,-0.5f), new(1,0)), new(new(-0.5f,0.5f,0.5f), new(0,0))
    ];

    protected override void LoadContent()
    {
        model = new BlockModelRenderer(GraphicsDevice);
        effect = new BasicEffect(GraphicsDevice) { TextureEnabled = true, LightingEnabled = false };
        cracks = CreateCracks(GraphicsDevice);
    }

    private static Texture2D[] CreateCracks(GraphicsDevice device)
    {
        // Random walks spreading from the centre; every stage reveals a longer part of them.
        var random = new Random(7);
        const int walks = 6, steps = 14;
        var paths = new List<Point>[walks];
        for (int w = 0; w < walks; w++)
        {
            var point = new Point(Size / 2, Size / 2);
            double angle = w * Math.PI * 2 / walks + random.NextDouble() * 0.6;
            paths[w] = [];
            for (int s = 0; s < steps; s++)
            {
                angle += (random.NextDouble() - 0.5) * 1.2;
                point = new Point(Math.Clamp(point.X + (int)Math.Round(Math.Cos(angle) * 1.2), 0, Size - 1),
                    Math.Clamp(point.Y + (int)Math.Round(Math.Sin(angle) * 1.2), 0, Size - 1));
                paths[w].Add(point);
            }
        }
        var textures = new Texture2D[Stages];
        for (int stage = 0; stage < Stages; stage++)
        {
            var data = new Color[Size * Size];
            int length = (stage + 1) * steps / Stages;
            foreach (var path in paths)
                for (int s = 0; s < length; s++)
                    data[path[s].Y * Size + path[s].X] = new Color(0, 0, 0, 200);
            textures[stage] = new Texture2D(device, Size, Size);
            textures[stage].SetData(data);
        }
        return textures;
    }

    public override void Draw(GameTime gameTime)
    {
        if (Block.Damaged.Count == 0 || scene.Camera == null) return;
        var depth = GraphicsDevice.DepthStencilState;
        var blend = GraphicsDevice.BlendState;
        var sampler = GraphicsDevice.SamplerStates[0];
        var rasterizer = GraphicsDevice.RasterizerState;
        try
        {
            GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
            GraphicsDevice.BlendState = BlendState.AlphaBlend;
            GraphicsDevice.SamplerStates[0] = SamplerState.PointClamp;
            GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
            effect.View = scene.Camera.View;
            effect.Projection = scene.Camera.Projection;
            foreach (var block in Block.Damaged)
            {
                if (block.MaxHealth <= 0) continue;
                float damage = 1f - Math.Clamp(block.Health.Value / (float)block.MaxHealth, 0f, 1f);
                int stage = Math.Clamp((int)Math.Ceiling(damage * Stages) - 1, 0, Stages - 1);
                if (block is ICrossedPlantBlock && block is IChunkBatchedBlock textured)
                {
                    effect.Texture = PlantCrack(textured.GetChunkTexture(), stage);
                    effect.World = Matrix.CreateScale(1.004f) * block.World;
                    GraphicsDevice.RasterizerState = RasterizerState.CullNone;
                    foreach (var pass in effect.CurrentTechnique.Passes)
                    {
                        pass.Apply();
                        GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleList, PlantQuads, 0, 4);
                    }
                    GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
                    continue;
                }
                effect.Texture = cracks[stage];
                effect.World = Matrix.CreateScale(1.004f) * block.World;
                model.Draw(effect);
            }
        }
        finally
        {
            GraphicsDevice.DepthStencilState = depth;
            GraphicsDevice.BlendState = blend;
            GraphicsDevice.SamplerStates[0] = sampler;
            GraphicsDevice.RasterizerState = rasterizer;
        }
    }

    private Texture2D PlantCrack(Texture2D texture, int stage)
    {
        var key = (texture, stage);
        if (plantCracks.TryGetValue(key, out var cached) && !cached.IsDisposed) return cached;
        foreach (var old in new List<(Texture2D texture, int stage)>(plantCracks.Keys))
            if (old.texture.IsDisposed)
            {
                plantCracks[old].Dispose();
                plantCracks.Remove(old);
            }
        var source = new Color[texture.Width * texture.Height];
        var damage = new Color[Size * Size];
        texture.GetData(source);
        cracks[stage].GetData(damage);
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
            if (source[(y * texture.Height / Size) * texture.Width + x * texture.Width / Size].A < 128)
                damage[y * Size + x] = Color.Transparent;
        var result = new Texture2D(GraphicsDevice, Size, Size);
        result.SetData(damage);
        plantCracks[key] = result;
        return result;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (cracks != null) foreach (var texture in cracks) texture.Dispose();
            foreach (var texture in plantCracks.Values) texture.Dispose();
            model?.Dispose();
            effect?.Dispose();
        }
        base.Dispose(disposing);
    }
}
