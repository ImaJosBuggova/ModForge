using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;

namespace ModForge.Client.World;

public sealed class ChunkMesh : IDisposable
{
    private static readonly VertexPositionTexture[] Cube =
    [
        new(new(-0.5f,-0.5f, 0.5f), new(0,1)), new(new(0.5f,-0.5f, 0.5f), new(1,1)),
        new(new(0.5f, 0.5f, 0.5f), new(1,0)), new(new(-0.5f, 0.5f, 0.5f), new(0,0)),
        new(new(-0.5f,-0.5f,-0.5f), new(1,1)), new(new(0.5f,-0.5f,-0.5f), new(0,1)),
        new(new(0.5f, 0.5f,-0.5f), new(0,0)), new(new(-0.5f, 0.5f,-0.5f), new(1,0)),
        new(new(-0.5f, 0.5f, 0.5f), new(0,1)), new(new(0.5f, 0.5f, 0.5f), new(1,1)),
        new(new(0.5f, 0.5f,-0.5f), new(1,0)), new(new(-0.5f, 0.5f,-0.5f), new(0,0)),
        new(new(-0.5f,-0.5f, 0.5f), new(0,0)), new(new(0.5f,-0.5f, 0.5f), new(1,0)),
        new(new(0.5f,-0.5f,-0.5f), new(1,1)), new(new(-0.5f,-0.5f,-0.5f), new(0,1)),
        new(new(-0.5f,-0.5f, 0.5f), new(1,1)), new(new(-0.5f, 0.5f, 0.5f), new(1,0)),
        new(new(-0.5f, 0.5f,-0.5f), new(0,0)), new(new(-0.5f,-0.5f,-0.5f), new(0,1)),
        new(new(0.5f,-0.5f, 0.5f), new(0,1)), new(new(0.5f, 0.5f, 0.5f), new(0,0)),
        new(new(0.5f, 0.5f,-0.5f), new(1,0)), new(new(0.5f,-0.5f,-0.5f), new(1,1))
    ];
    private static readonly int[] Indices =
    [
        2,1,0,3,2,0, 4,5,6,4,6,7, 18,17,16,19,18,16,
        20,21,22,20,22,23, 10,9,8,11,10,8, 12,13,14,12,14,15
    ];
    private static readonly (int x, int y, int z)[] Neighbors =
    [ (0,0,1), (0,0,-1), (-1,0,0), (1,0,0), (0,1,0), (0,-1,0) ];
    private static readonly ((int x, int y, int z) U, (int x, int y, int z) V)[] FaceAxes =
    [
        ((1,0,0), (0,1,0)), ((1,0,0), (0,1,0)),
        ((0,1,0), (0,0,1)), ((0,1,0), (0,0,1)),
        ((1,0,0), (0,0,1)), ((1,0,0), (0,0,1))
    ];
    private static readonly int[] FaceVertexOffsets = [0, 4, 16, 20, 8, 12];
    private const float AmbientOcclusionStep = 0.15f;
    private const int SectionSize = 4;
    private readonly Chunk chunk;
    private readonly Dictionary<(int, int, int), List<Block>> sections = new();
    private readonly Dictionary<(int, int, int), Block> occupied = new();
    private readonly Dictionary<(int, int, int), List<(Texture2D texture, VertexBuffer buffer, int count, bool transparent)>> batches = new();
    private readonly HashSet<(int, int, int)> dirtySections = new();
    private readonly Dictionary<Texture2D, IAnimatedChunkBatchedBlock> animatedTextures = new();
    private readonly HashSet<Texture2D> cutoutTextures = new();

    public ChunkMesh(Chunk chunk)
    {
        this.chunk = chunk;
        foreach (var block in chunk.OfType<Block>()
            .Where(block => block is IChunkBatchedBlock && block.GetType().IsDefined(typeof(ChunkBatchedAttribute), false)))
            AddBlock(block);
        foreach (var section in sections.Keys) RebuildSection(section);
    }

    private static (int, int, int) Position(Block block) =>
        ((int)block.Position.X, (int)block.Position.Y, (int)block.Position.Z);

    private (int, int, int) Section((int x, int y, int z) position) =>
        ((int)Math.Floor((position.x - chunk.Octree.Bounds.Min.X) / SectionSize),
         (int)Math.Floor((position.y - chunk.Octree.Bounds.Min.Y) / SectionSize),
         (int)Math.Floor((position.z - chunk.Octree.Bounds.Min.Z) / SectionSize));

    private void AddBlock(Block block)
    {
        var position = Position(block);
        var section = Section(position);
        if (!sections.TryGetValue(section, out var blocks)) sections[section] = blocks = new();
        blocks.Add(block);
        occupied[position] = block;
    }

    private void RemoveBlock(Block block)
    {
        var position = Position(block);
        var section = Section(position);
        if (sections.TryGetValue(section, out var blocks) && blocks.Remove(block))
        {
            if (blocks.Count == 0) sections.Remove(section);
            occupied.Remove(position);
        }
    }

    internal void ApplyChange(Block removed, Block added)
    {
        void Mark(Block block)
        {
            if (block == null) return;
            var (x, y, z) = Position(block);
            // Face corners sample a 3x3x3 neighborhood, including diagonals.
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            for (int dz = -1; dz <= 1; dz++)
                dirtySections.Add(Section((x + dx, y + dy, z + dz)));
        }
        Mark(removed);
        Mark(added);
        if (removed != null) RemoveBlock(removed);
        if (added != null) AddBlock(added);
    }

    internal void FlushChanges()
    {
        foreach (var section in dirtySections) RebuildSection(section);
        dirtySections.Clear();
    }

    internal void InvalidateBoundary(int dx, int dy, int dz)
    {
        int last = ((int)chunk.Octree.Bounds.Size().X - 1) / SectionSize;
        foreach (var section in sections.Keys)
            if ((dx == 0 || section.Item1 == (dx < 0 ? 0 : last)) &&
                (dy == 0 || section.Item2 == (dy < 0 ? 0 : last)) &&
                (dz == 0 || section.Item3 == (dz < 0 ? 0 : last)))
                dirtySections.Add(section);
    }

    internal void InvalidatePosition((int x, int y, int z) position) => dirtySections.Add(Section(position));

    private void RebuildSection((int, int, int) section)
    {
        if (batches.Remove(section, out var oldBatches))
            foreach (var (_, buffer, _, _) in oldBatches) buffer.Dispose();
        if (!sections.TryGetValue(section, out var blocks)) return;
        var scene = chunk.Parent as GameScene;
        var vertices = new Dictionary<(Texture2D texture, bool transparent), List<VertexPositionColorTexture>>();
        Span<Color> faceColors = stackalloc Color[4];
        foreach (var block in blocks)
        {
            var texturedBlock = (IChunkBatchedBlock)block;
            var position = block.Position;
            var tint = block.ChunkTint;
            bool fluidAbove = block.IsFluid && GetBlock(((int)position.X, (int)position.Y + 1, (int)position.Z), scene)?.IsFluid == true;
            for (int face = 0; face < Neighbors.Length; face++)
            {
                var neighbor = Neighbors[face];
                var neighborPosition = ((int)position.X + neighbor.x, (int)position.Y + neighbor.y, (int)position.Z + neighbor.z);
                var adjacent = GetBlock(neighborPosition, scene);
                bool fluidStep = false;
                if (adjacent != null)
                {
                    if (!adjacent.IsTransparent && !(block.IsFluid && face == 4 && !fluidAbove)) continue;
                    if (block.IsFluid && adjacent.IsFluid)
                    {
                        fluidStep = face < 4 && fluidAbove &&
                            GetBlock((neighborPosition.Item1, neighborPosition.Item2 + 1, neighborPosition.Item3), scene)?.IsFluid != true;
                        if (!fluidStep) continue;
                    }
                }
                var texture = texturedBlock.GetChunkTexture(face);
                if (block.IsCutout) cutoutTextures.Add(texture);
                if (block is IAnimatedChunkBatchedBlock animated)
                    animatedTextures[texture] = animated;
                var key = (texture, block.IsTransparent && !block.IsCutout);
                if (!vertices.TryGetValue(key, out var batch)) vertices[key] = batch = new();
                for (int corner = 0; corner < 4; corner++)
                {
                    float occlusion = block.IsSolid && !block.IsFluid &&
                        (!block.IsTransparent || block.IsCutout)
                        ? FaceOcclusion(position, face, Cube[FaceVertexOffsets[face] + corner].Position, scene)
                        : 1f;
                    faceColors[corner] = Shade(tint, occlusion);
                }
                for (int index = 0; index < 6; index++)
                {
                    int cubeIndex = Indices[face * 6 + index];
                    var vertex = Cube[cubeIndex];
                    if (block.IsFluid)
                    {
                        if (fluidStep && vertex.Position.Y < 0f)
                            vertex.Position.Y = 0.375f;
                        else if (!fluidAbove && vertex.Position.Y > 0f)
                            vertex.Position.Y = 0.375f;
                    }
                    batch.Add(new VertexPositionColorTexture(vertex.Position + position,
                        faceColors[cubeIndex - FaceVertexOffsets[face]], vertex.TextureCoordinate));
                }
            }
        }
        var sectionBatches = new List<(Texture2D texture, VertexBuffer buffer, int count, bool transparent)>();
        foreach (var ((texture, transparent), batch) in vertices)
        {
            if (batch.Count == 0) continue;
            var buffer = new VertexBuffer(chunk.GraphicsDevice, typeof(VertexPositionColorTexture), batch.Count, BufferUsage.WriteOnly);
            buffer.SetData(batch.ToArray());
            sectionBatches.Add((texture, buffer, batch.Count, transparent));
        }
        if (sectionBatches.Count > 0) batches.Add(section, sectionBatches);
    }

    private Block GetBlock((int x, int y, int z) position, GameScene scene) =>
        occupied.GetValueOrDefault(position) ?? scene?.GetChunkBlock(position);

    private float FaceOcclusion(Vector3 blockPosition, int face, Vector3 corner, GameScene scene)
    {
        var (nx, ny, nz) = Neighbors[face];
        var (u, v) = FaceAxes[face];
        int uSign = u.x != 0 ? (corner.X > 0 ? 1 : -1) :
            u.y != 0 ? (corner.Y > 0 ? 1 : -1) : (corner.Z > 0 ? 1 : -1);
        int vSign = v.x != 0 ? (corner.X > 0 ? 1 : -1) :
            v.y != 0 ? (corner.Y > 0 ? 1 : -1) : (corner.Z > 0 ? 1 : -1);
        int x = (int)blockPosition.X;
        int y = (int)blockPosition.Y;
        int z = (int)blockPosition.Z;
        bool sideU = Occludes((x + nx + u.x * uSign, y + ny + u.y * uSign, z + nz + u.z * uSign), scene);
        bool sideV = Occludes((x + nx + v.x * vSign, y + ny + v.y * vSign, z + nz + v.z * vSign), scene);
        bool cornerBlock = Occludes((x + nx + u.x * uSign + v.x * vSign,
            y + ny + u.y * uSign + v.y * vSign, z + nz + u.z * uSign + v.z * vSign), scene);
        return OcclusionFactor(sideU, sideV, cornerBlock);
    }

    private static float OcclusionFactor(bool sideU, bool sideV, bool cornerBlock)
    {
        int level = sideU && sideV ? 3 : (sideU ? 1 : 0) + (sideV ? 1 : 0) + (cornerBlock ? 1 : 0);
        return 1f - level * AmbientOcclusionStep;
    }

    private bool Occludes((int x, int y, int z) position, GameScene scene)
    {
        var block = GetBlock(position, scene);
        return block != null && block.IsSolid && !block.IsTransparent;
    }

    private static Color Shade(Color tint, float brightness) => new(
        (byte)(tint.R * brightness),
        (byte)(tint.G * brightness),
        (byte)(tint.B * brightness),
        tint.A);

    internal void DrawShadow(Effect effect, GameTime gameTime)
    {
        FlushChanges();
        foreach (var (texture, animated) in animatedTextures)
            animated.UpdateChunkTexture(texture, gameTime);
        foreach (var section in batches.Values)
        foreach (var (texture, buffer, count, transparent) in section)
        {
            if (transparent) continue;
            effect.Parameters["BlockTexture"].SetValue(texture);
            effect.Parameters["Cutout"].SetValue(cutoutTextures.Contains(texture) ? 1f : 0f);
            chunk.GraphicsDevice.SetVertexBuffer(buffer);
            foreach (var pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                chunk.GraphicsDevice.DrawPrimitives(PrimitiveType.TriangleList, 0, count / 3);
            }
        }
    }

    public void Draw(GameTime gameTime, bool transparent)
    {
        FlushChanges();
        if (batches.Count == 0 || chunk.Game.Scene is not GameScene scene) return;
        var bounds = chunk.Octree.Bounds;
        bounds.Min -= new Vector3(0.5f);
        bounds.Max += new Vector3(0.5f);
        if (scene.ViewFrustum.Contains(bounds) == ContainmentType.Disjoint) return;
        foreach (var (texture, animated) in animatedTextures)
            animated.UpdateChunkTexture(texture, gameTime);
        var effect = scene.ChunkEffect;
        effect.World = Matrix.Identity;
        effect.View = scene.Camera.View;
        effect.Projection = scene.Camera.Projection;
        effect.DiffuseColor = new Vector3(scene.WorldLight);
        var cutout = scene.CutoutEffect;
        cutout.World = effect.World;
        cutout.View = effect.View;
        cutout.Projection = effect.Projection;
        cutout.DiffuseColor = effect.DiffuseColor;
        var device = chunk.GraphicsDevice;
        var oldBlend = device.BlendState;
        var oldDepth = device.DepthStencilState;
        var oldRasterizer = device.RasterizerState;
        device.RasterizerState = transparent ? RasterizerState.CullNone : oldRasterizer;
        try
        {
            foreach (var section in batches.Values)
            foreach (var (texture, buffer, count, isTransparent) in section)
            {
                if (transparent != isTransparent) continue;
                device.BlendState = transparent ? BlendState.AlphaBlend : BlendState.Opaque;
                device.DepthStencilState = transparent ? DepthStencilState.DepthRead : DepthStencilState.Default;
                Effect active;
                if (!transparent && scene.SunShadows?.Active == true)
                {
                    active = scene.SunShadows.ColorEffect();
                    active.Parameters["BlockTexture"].SetValue(texture);
                    active.Parameters["Cutout"].SetValue(cutoutTextures.Contains(texture) ? 1f : 0f);
                }
                else if (cutoutTextures.Contains(texture))
                {
                    cutout.Texture = texture;
                    active = cutout;
                }
                else
                {
                    effect.Alpha = transparent ? 0.65f : 1f;
                    effect.Texture = texture;
                    active = effect;
                }
                chunk.GraphicsDevice.SetVertexBuffer(buffer);
                foreach (var pass in active.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    chunk.GraphicsDevice.DrawPrimitives(PrimitiveType.TriangleList, 0, count / 3);
                }
            }
        }
        finally
        {
            effect.Alpha = 1f;
            device.BlendState = oldBlend;
            device.DepthStencilState = oldDepth;
            device.RasterizerState = oldRasterizer;
        }
    }

    public void Dispose()
    {
        foreach (var section in batches.Values)
            foreach (var (_, buffer, _, _) in section) buffer.Dispose();
    }
}