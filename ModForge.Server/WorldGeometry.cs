using System.Numerics;
using Microsoft.EntityFrameworkCore;
using ModForge.Core;
using ModForge.Server.Model;

namespace ModForge.Server;

public sealed class WorldGeometry(DbFactory dbFactory, WorldGen worldGen, BlockRegistry? registry = null)
{
    private readonly object cacheLock = new();
    private readonly Dictionary<(int, int, int), (HashSet<(int, int, int)> solid, HashSet<(int, int, int)> fluid)> cache = new();
    private readonly Dictionary<(int, int, int), LinkedListNode<(int, int, int)>> orderNodes = new();
    private readonly LinkedList<(int, int, int)> order = new();

    public void Invalidate(int x, int y, int z)
    {
        var key = (x, y, z);
        lock (cacheLock)
        {
            if (!cache.Remove(key) || !orderNodes.Remove(key, out var node)) return;
            order.Remove(node);
        }
    }

    private bool IsBlock(int x, int y, int z, bool fluid)
    {
        int size = WorldSettings.ChunkSize;
        var key = ((int)Math.Floor((double)x / size), (int)Math.Floor((double)y / size),
            (int)Math.Floor((double)z / size));
        lock (cacheLock)
        {
            if (!cache.TryGetValue(key, out var blocks))
            {
                using var ctx = dbFactory.CreateDbContext();
                var chunk = ctx.Chunks.AsNoTracking().Include(c => c.Blocks)
                    .FirstOrDefault(c => c.X == key.Item1 && c.Y == key.Item2 && c.Z == key.Item3);
                var source = chunk?.Blocks ?? worldGen.GenerateChunkBlocks(key.Item1, key.Item2, key.Item3);
                blocks = (new HashSet<(int, int, int)>(), new HashSet<(int, int, int)>());
                foreach (var block in source)
                    if (registry?.IsSolid(block.Type) != false)
                        blocks.solid.Add((block.X, block.Y, block.Z));
                    else if (registry.TryGetFluid(block.Type, out _, out _))
                        blocks.fluid.Add((block.X, block.Y, block.Z));
                if (cache.Count >= 256)
                {
                    var oldest = order.First!;
                    cache.Remove(oldest.Value);
                    orderNodes.Remove(oldest.Value);
                    order.RemoveFirst();
                }
                cache.Add(key, blocks);
                orderNodes.Add(key, order.AddLast(key));
            }
            return (fluid ? blocks.fluid : blocks.solid).Contains(
                (x - key.Item1 * size, y - key.Item2 * size, z - key.Item3 * size));
        }
    }

    private bool IsSolid(int x, int y, int z) => IsBlock(x, y, z, false);

    public bool CollidesBox(Vector3 min, Vector3 max)
    {
        const float epsilon = 0.001f;
        for (int x = (int)Math.Ceiling(min.X - 0.5f + epsilon); x <= Math.Floor(max.X + 0.5f - epsilon); x++)
        for (int y = (int)Math.Ceiling(min.Y - 0.5f + epsilon); y <= Math.Floor(max.Y + 0.5f - epsilon); y++)
        for (int z = (int)Math.Ceiling(min.Z - 0.5f + epsilon); z <= Math.Floor(max.Z + 0.5f - epsilon); z++)
            if (IsSolid(x, y, z)) return true;
        return false;
    }

    public bool Collides(Vector3 feet)
    {
        var min = feet + new Vector3(-0.3f, 0, -0.3f);
        var max = feet + new Vector3(0.3f, 1.9f, 0.3f);
        return CollidesBox(min, max);
    }

    public bool IsGrounded(Vector3 feet) => Collides(feet - new Vector3(0, 0.2f, 0));

    public bool IntersectsFluid(Vector3 feet)
    {
        if (registry?.HasFluids != true) return false;
        var min = feet + new Vector3(-0.3f, 0, -0.3f);
        var max = feet + new Vector3(0.3f, 1.9f, 0.3f);
        const float epsilon = 0.001f;
        for (int x = (int)Math.Ceiling(min.X - 0.5f + epsilon); x <= Math.Floor(max.X + 0.5f - epsilon); x++)
        for (int y = (int)Math.Ceiling(min.Y - 0.5f + epsilon); y <= Math.Floor(max.Y + 0.5f - epsilon); y++)
        for (int z = (int)Math.Ceiling(min.Z - 0.5f + epsilon); z <= Math.Floor(max.Z + 0.5f - epsilon); z++)
            if (IsBlock(x, y, z, true)) return true;
        return false;
    }

    public bool PathClear(Vector3 from, Vector3 to)
    {
        int steps = Math.Max(1, (int)Math.Ceiling(Vector3.Distance(from, to) / 0.1));
        for (int i = 1; i <= steps; i++)
            if (Collides(Vector3.Lerp(from, to, (float)i / steps))) return false;
        return true;
    }

    public bool CanHit(Vector3 eye, Vector3 direction, Vector3 target, float range)
    {
        if (!RayBox(eye, direction, target + new Vector3(-0.3f, 0, -0.3f),
            target + new Vector3(0.3f, 1.9f, 0.3f), range, out float targetDistance))
            return false;
        Vector3 end = eye + direction * targetDistance;
        var min = Vector3.Min(eye, end);
        var max = Vector3.Max(eye, end);
        for (int x = (int)Math.Ceiling(min.X - 0.5f); x <= Math.Floor(max.X + 0.5f); x++)
        for (int y = (int)Math.Ceiling(min.Y - 0.5f); y <= Math.Floor(max.Y + 0.5f); y++)
        for (int z = (int)Math.Ceiling(min.Z - 0.5f); z <= Math.Floor(max.Z + 0.5f); z++)
        {
            var center = new Vector3(x, y, z);
            if (IsSolid(x, y, z) && RayBox(eye, direction, center - new Vector3(0.5f),
                center + new Vector3(0.5f), targetDistance, out float distance) && distance < targetDistance)
                return false;
        }
        return true;
    }

    private static bool RayBox(Vector3 origin, Vector3 direction, Vector3 min, Vector3 max,
        float range, out float distance)
    {
        float near = 0, far = range;
        for (int axis = 0; axis < 3; axis++)
        {
            float o = origin[axis], d = direction[axis];
            if (Math.Abs(d) < 0.000001f)
            {
                if (o < min[axis] || o > max[axis]) { distance = 0; return false; }
                continue;
            }
            float a = (min[axis] - o) / d, b = (max[axis] - o) / d;
            near = Math.Max(near, Math.Min(a, b));
            far = Math.Min(far, Math.Max(a, b));
            if (near > far) { distance = 0; return false; }
        }
        distance = near;
        return true;
    }
}
