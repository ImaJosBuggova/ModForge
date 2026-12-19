using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using ModForge.Client.Blocks;

namespace ModForge.Client.World;

public class OctreeNode
{
    public BoundingBox Bounds;
    public List<Block> Blocks = [];
    public OctreeNode[] Children;

    public bool IsLeaf => Children == null;

    public OctreeNode(BoundingBox bounds)
    {
        Bounds = bounds;
    }

    public void Insert(Block block)
    {
        if (!Bounds.Intersects(block.BoundingBox))
            return;

        if (IsLeaf)
        {
            Blocks.Add(block);

            // Stop at 2x2x2 blocks
            if (Bounds.Size().X > 2)
                Subdivide();
        }
        else
        {
            foreach (var child in Children)
                child.Insert(block);
        }
    }

    public void Remove(Block block)
    {
        if (!Bounds.Intersects(block.BoundingBox))
            return;

        if (IsLeaf)
            Blocks.Remove(block);
        else
            foreach (var child in Children)
                child.Remove(block);
    }

    void Subdivide()
    {
        Children = new OctreeNode[8];

        Vector3 min = Bounds.Min;
        Vector3 max = Bounds.Max;
        Vector3 center = (min + max) * 0.5f;

        int i = 0;
        for (int x = 0; x < 2; x++)
        for (int y = 0; y < 2; y++)
        for (int z = 0; z < 2; z++)
        {
            Vector3 childMin = new(
                x == 0 ? min.X : center.X,
                y == 0 ? min.Y : center.Y,
                z == 0 ? min.Z : center.Z
            );

            Vector3 childMax = new(
                x == 0 ? center.X : max.X,
                y == 0 ? center.Y : max.Y,
                z == 0 ? center.Z : max.Z
            );

            Children[i++] = new OctreeNode(new BoundingBox(childMin, childMax));
        }

        foreach (var block in Blocks)
            foreach (var child in Children)
                child.Insert(block);

        Blocks.Clear();
    }

    public bool Raycast(Ray ray, float maxDistance, out Block hitBlock, out float hitDistance)
    {
        hitBlock = null;
        hitDistance = maxDistance;
    
        RaycastNode(ray, this, ref hitBlock, ref hitDistance);
        return hitBlock != null;
    }
    
    void RaycastNode(Ray ray, OctreeNode node, ref Block hitBlock, ref float closest)
    {
        if (!ray.Intersects(node.Bounds, out float nodeDist) || nodeDist > closest)
            return;
    
        if (node.IsLeaf)
        {
            foreach (var block in node.Blocks)
            {
                float? d = ray.Intersects(block.BoundingBox);
                if (d.HasValue && d.Value < closest)
                {
                    closest = d.Value;
                    hitBlock = block;
                }
            }
        }
        else
        {
            // Traverse children ordered by distance
            var ordered = node.Children
                .Select(c => new { Node = c, Dist = ray.Intersects(c.Bounds) })
                .Where(x => x.Dist.HasValue)
                .OrderBy(x => x.Dist.Value);
    
            foreach (var child in ordered)
                RaycastNode(ray, child.Node, ref hitBlock, ref closest);
        }
    }

    public void Query(BoundingBox area, List<Block> result)
    {
        if (!Bounds.Intersects(area))
            return;

        if (IsLeaf)
        {
            result.AddRange(Blocks);
        }
        else
        {
            foreach (var child in Children)
                child.Query(area, result);
        }
    }
}
