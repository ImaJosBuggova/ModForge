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
    private readonly Chunk chunk;
    private readonly List<(Texture2D texture, VertexBuffer buffer, int count)> batches = new();

    public ChunkMesh(Chunk chunk)
    {
        this.chunk = chunk;
        var blocks = chunk.OfType<Block>()
            .Where(block => block is IChunkBatchedBlock && block.GetType().IsDefined(typeof(ChunkBatchedAttribute), false)).ToArray();
        var occupied = blocks.Select(block => ((int)block.Position.X, (int)block.Position.Y, (int)block.Position.Z)).ToHashSet();
        var vertices = new Dictionary<Texture2D, List<VertexPositionTexture>>();
        foreach (var block in blocks)
        {
            var texture = ((IChunkBatchedBlock)block).GetChunkTexture();
            if (!vertices.TryGetValue(texture, out var batch)) vertices[texture] = batch = new();
            var position = block.Position;
            for (int face = 0; face < Neighbors.Length; face++)
            {
                var neighbor = Neighbors[face];
                if (occupied.Contains(((int)position.X + neighbor.x, (int)position.Y + neighbor.y, (int)position.Z + neighbor.z))) continue;
                for (int index = 0; index < 6; index++)
                {
                    var vertex = Cube[Indices[face * 6 + index]];
                    batch.Add(new VertexPositionTexture(vertex.Position + position, vertex.TextureCoordinate));
                }
            }
        }
        foreach (var (texture, batch) in vertices)
        {
            if (batch.Count == 0) continue;
            var buffer = new VertexBuffer(chunk.GraphicsDevice, typeof(VertexPositionTexture), batch.Count, BufferUsage.WriteOnly);
            buffer.SetData(batch.ToArray());
            batches.Add((texture, buffer, batch.Count));
        }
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
        foreach (var (texture, buffer, count) in batches)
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
        foreach (var (_, buffer, _) in batches) buffer.Dispose();
    }
}