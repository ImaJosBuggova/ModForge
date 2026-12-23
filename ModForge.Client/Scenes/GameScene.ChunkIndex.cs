using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ModForge.Client.World;

namespace ModForge.Client.Scenes;

public partial class GameScene
{
    private readonly Dictionary<(int x, int y, int z), List<Chunk>> spatialChunks = new();
    private readonly HashSet<Chunk> transparentChunks = new();
    private readonly HashSet<Chunk> shadowChunks = new();
    internal IEnumerable<Chunk> TransparentChunks => transparentChunks;
    internal IEnumerable<Chunk> ShadowChunks => shadowChunks;

    public override void Add(GameObject item)
    {
        base.Add(item);
        IndexChunk(item);
    }

    protected override void AddLocal(GameObject item)
    {
        base.AddLocal(item);
        IndexChunk(item);
    }

    private void IndexChunk(GameObject item)
    {
        if (item is not Chunk chunk) return;
        var key = ChunkPosition(chunk.Octree.Bounds.Min);
        SetChunkRanges(key, chunk);
        if (!spatialChunks.TryGetValue(key, out var group)) spatialChunks[key] = group = [];
        group.Add(chunk);
        if (chunk.HasTransparentBlocks) transparentChunks.Add(chunk);
        if (chunk.HasShadowCasters) shadowChunks.Add(chunk);
    }

    internal void UpdateChunkRenderTypes(Chunk chunk)
    {
        if (!ContainsIndexedChunk(chunk)) return;
        if (chunk.HasTransparentBlocks) transparentChunks.Add(chunk);
        else transparentChunks.Remove(chunk);
        if (chunk.HasShadowCasters) shadowChunks.Add(chunk);
        else shadowChunks.Remove(chunk);
    }

    internal bool ContainsIndexedChunk(Chunk chunk) =>
        spatialChunks.TryGetValue(ChunkPosition(chunk.Octree.Bounds.Min), out var group) && group.Contains(chunk);

    public override bool Remove(GameObject item)
    {
        if (item is Chunk chunk)
        {
            drawingChunks.Remove(chunk);
            transparentChunks.Remove(chunk);
            shadowChunks.Remove(chunk);
            var key = ChunkPosition(chunk.Octree.Bounds.Min);
            if (spatialChunks.TryGetValue(key, out var group))
            {
                group.Remove(chunk);
                if (group.Count == 0) spatialChunks.Remove(key);
            }
        }
        return base.Remove(item);
    }

    public override void Clear()
    {
        base.Clear();
        spatialChunks.Clear();
        transparentChunks.Clear();
        shadowChunks.Clear();
    }

    internal IEnumerable<Chunk> ChunksIntersecting(BoundingBox bounds)
    {
        var min = ChunkPosition(bounds.Min - new Vector3(0.5f));
        var max = ChunkPosition(bounds.Max + new Vector3(0.5f));
        for (int x = min.x; x <= max.x; x++)
        for (int y = min.y; y <= max.y; y++)
        for (int z = min.z; z <= max.z; z++)
            if (spatialChunks.TryGetValue((x, y, z), out var group))
                foreach (var chunk in group)
                    if (chunk.Octree.Intersects(bounds)) yield return chunk;
    }
}
