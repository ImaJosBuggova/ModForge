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
    private const int SectionSize = 8;
    private readonly Chunk chunk;
    private readonly Dictionary<(int, int, int), List<Block>> sections = new();
    private readonly Dictionary<(int, int, int), int> occupied = new();
    private readonly Dictionary<(int, int, int), List<(Texture2D texture, VertexBuffer buffer, int count)>> batches = new();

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
        occupied[position] = occupied.GetValueOrDefault(position) + 1;
    }

    private void RemoveBlock(Block block)
    {
        var position = Position(block);
        var section = Section(position);
        if (sections.TryGetValue(section, out var blocks) && blocks.Remove(block))
        {
            if (blocks.Count == 0) sections.Remove(section);
            if (--occupied[position] == 0) occupied.Remove(position);
        }
    }

    internal void ApplyChange(Block removed, Block added)
    {
        var affected = new HashSet<(int, int, int)>();
        void Mark(Block block)
        {
            if (block == null) return;
            var (x, y, z) = Position(block);
            affected.Add(Section((x, y, z)));
            // Faces on either side of a section boundary depend on the same occupancy.
            foreach (var (dx, dy, dz) in Neighbors)
                affected.Add(Section((x + dx, y + dy, z + dz)));
        }
        Mark(removed);
        Mark(added);
        if (removed != null) RemoveBlock(removed);
        if (added != null) AddBlock(added);
        foreach (var section in affected) RebuildSection(section);
    }

    private void RebuildSection((int, int, int) section)
    {
        if (batches.Remove(section, out var oldBatches))
            foreach (var (_, buffer, _) in oldBatches) buffer.Dispose();
        if (!sections.TryGetValue(section, out var blocks)) return;
        var vertices = new Dictionary<Texture2D, List<VertexPositionTexture>>();
        foreach (var block in blocks)
        {
            var texturedBlock = (IChunkBatchedBlock)block;
            var position = block.Position;
            for (int face = 0; face < Neighbors.Length; face++)
            {
                var neighbor = Neighbors[face];
                if (occupied.ContainsKey(((int)position.X + neighbor.x, (int)position.Y + neighbor.y, (int)position.Z + neighbor.z))) continue;
                var texture = texturedBlock.GetChunkTexture(face);
                if (!vertices.TryGetValue(texture, out var batch)) vertices[texture] = batch = new();
                for (int index = 0; index < 6; index++)
                {
                    var vertex = Cube[Indices[face * 6 + index]];
                    batch.Add(new VertexPositionTexture(vertex.Position + position, vertex.TextureCoordinate));
                }
            }
        }
        var sectionBatches = new List<(Texture2D texture, VertexBuffer buffer, int count)>();
        foreach (var (texture, batch) in vertices)
        {
            if (batch.Count == 0) continue;
            var buffer = new VertexBuffer(chunk.GraphicsDevice, typeof(VertexPositionTexture), batch.Count, BufferUsage.WriteOnly);
            buffer.SetData(batch.ToArray());
            sectionBatches.Add((texture, buffer, batch.Count));
        }
        if (sectionBatches.Count > 0) batches.Add(section, sectionBatches);
    }

    public void Draw()
    {
        if (batches.Count == 0 || chunk.Game.Scene is not GameScene scene) return;
        var bounds = chunk.Octree.Bounds;
        bounds.Min -= new Vector3(0.5f);
        bounds.Max += new Vector3(0.5f);
        if (scene.ViewFrustum.Contains(bounds) == ContainmentType.Disjoint) return;
        var effect = scene.ChunkEffect;
        effect.World = Matrix.Identity;
        effect.View = scene.Camera.View;
        effect.Projection = scene.Camera.Projection;
        effect.DiffuseColor = new Vector3(scene.WorldLight);
        foreach (var section in batches.Values)
        foreach (var (texture, buffer, count) in section)
        {
            effect.Texture = texture;
            chunk.GraphicsDevice.SetVertexBuffer(buffer);
            foreach (var pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                chunk.GraphicsDevice.DrawPrimitives(PrimitiveType.TriangleList, 0, count / 3);
            }
        }
    }

    public void Dispose()
    {
        foreach (var section in batches.Values)
            foreach (var (_, buffer, _) in section) buffer.Dispose();
    }
}