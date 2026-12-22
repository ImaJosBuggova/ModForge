using Microsoft.EntityFrameworkCore;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server.Model;

namespace ModForge.Server;

// The caller serializes ticks with block interactions and chunk snapshots.
public sealed class FluidSimulation(DbFactory dbFactory, BlockRegistry registry,
    Func<(int, int, int), bool> activeChunk, Action<int, int, int> invalidateGeometry,
    Action<(int, int, int), BlockInteractionUpdate> broadcast)
{
    private const int CellsPerTick = 64;
    private static readonly (int x, int y, int z)[] Faces =
        [(-1, 0, 0), (1, 0, 0), (0, -1, 0), (0, 1, 0), (0, 0, -1), (0, 0, 1)];
    private static readonly (int x, int z)[] Sides = [(-1, 0), (1, 0), (0, -1), (0, 1)];
    private readonly Queue<(int x, int y, int z)> queue = new();
    private readonly HashSet<(int x, int y, int z)> queued = new();

    public void BlockChanged((int x, int y, int z) position, bool nearFluid)
    {
        if (nearFluid) Changed(position);
    }

    public void Changed((int x, int y, int z) position)
    {
        Enqueue(position);
        foreach (var face in Faces) Enqueue((position.x + face.x, position.y + face.y, position.z + face.z));
        foreach (var side in Sides) Enqueue((position.x + side.x, position.y + 1, position.z + side.z));
    }

    private void Enqueue((int x, int y, int z) position)
    {
        if (Math.Abs((long)position.x) > BlockInteractionProtocol.MaxCoordinate ||
            Math.Abs((long)position.y) > BlockInteractionProtocol.MaxCoordinate ||
            Math.Abs((long)position.z) > BlockInteractionProtocol.MaxCoordinate) return;
        if (queued.Add(position)) queue.Enqueue(position);
    }

    public void ActivateChunk(int x, int y, int z)
    {
        var types = registry.FluidTypes;
        if (types.Length == 0) return;
        using var context = dbFactory.CreateDbContext();
        var candidates = from chunk in context.Chunks.AsNoTracking()
            join block in context.Blocks.AsNoTracking() on (int?)chunk.Id equals EF.Property<int?>(block, "ChunkId")
            where (chunk.X == x && chunk.Y == y && chunk.Z == z) ||
                (chunk.X == x - 1 && chunk.Y == y && chunk.Z == z && block.X == WorldSettings.ChunkSize - 1) ||
                (chunk.X == x + 1 && chunk.Y == y && chunk.Z == z && block.X == 0) ||
                (chunk.X == x && chunk.Y == y - 1 && chunk.Z == z && block.Y == WorldSettings.ChunkSize - 1) ||
                (chunk.X == x && chunk.Y == y + 1 && chunk.Z == z && block.Y == 0) ||
                (chunk.X == x && chunk.Y == y && chunk.Z == z - 1 && block.Z == WorldSettings.ChunkSize - 1) ||
                (chunk.X == x && chunk.Y == y && chunk.Z == z + 1 && block.Z == 0)
            select new { Cx = chunk.X, Cy = chunk.Y, Cz = chunk.Z, block.X, block.Y, block.Z,
                block.Type, block.Surface };
        if (!candidates.Any(block => types.Contains(block.Type))) return;
        var blocks = candidates.ToArray();
        var occupied = new Dictionary<(int x, int y, int z), (string type, bool surface)>(blocks.Length);
        foreach (var block in blocks)
        {
            var position = (block.Cx * WorldSettings.ChunkSize + block.X, block.Cy * WorldSettings.ChunkSize + block.Y,
                block.Cz * WorldSettings.ChunkSize + block.Z);
            occupied.TryAdd(position, (block.Type, block.Surface));
        }
        var active = (x, y, z);
        foreach (var (position, block) in occupied)
        {
            if (!registry.TryGetFluid(block.type, out _, out int level)) continue;
            bool inside = ChunkOf(position) == active;
            if (!inside && !activeChunk(ChunkOf(position))) continue;
            if (level != 0) Enqueue(position);
            if (inside && Faces.Any(face =>
                occupied.TryGetValue((position.x + face.x, position.y + face.y, position.z + face.z), out var adjacent) &&
                !adjacent.surface && registry.IsSolid(adjacent.type))) Enqueue(position);
            var below = (position.x, position.y - 1, position.z);
            if ((inside || ChunkOf(below) == active) && activeChunk(ChunkOf(below)) &&
                !occupied.ContainsKey(below)) Enqueue(below);
            foreach (var side in Sides)
            {
                var target = (position.x + side.x, position.y, position.z + side.z);
                if ((inside || ChunkOf(target) == active) && activeChunk(ChunkOf(target)) &&
                    !occupied.ContainsKey(target)) Enqueue(target);
            }
        }
    }

    public void Tick()
    {
        if (queue.Count == 0) return;
        using var context = dbFactory.CreateDbContext();
        var chunks = new Dictionary<(int, int, int), (Chunk? chunk, Dictionary<(int, int, int), Block> blocks)>();
        var updates = new List<BlockInteractionUpdate>();
        var processed = new List<(int x, int y, int z)>();
        var changed = new HashSet<(int x, int y, int z)>();
        var invalidated = new HashSet<(int, int, int)>();
        var bounds = new Dictionary<(int, int, int), (int minX, int maxX, int minY, int maxY, int minZ, int maxZ)>();
        void Include((int x, int y, int z) pos)
        {
            var key = ChunkOf(pos);
            var local = Local(pos, key);
            if (bounds.TryGetValue(key, out var b))
                bounds[key] = (Math.Min(b.minX, local.Item1), Math.Max(b.maxX, local.Item1),
                    Math.Min(b.minY, local.Item2), Math.Max(b.maxY, local.Item2),
                    Math.Min(b.minZ, local.Item3), Math.Max(b.maxZ, local.Item3));
            else bounds[key] = (local.Item1, local.Item1, local.Item2, local.Item2, local.Item3, local.Item3);
        }
        foreach (var pos in queue.Take(CellsPerTick))
        {
            Include(pos);
            foreach (var face in Faces) Include((pos.x + face.x, pos.y + face.y, pos.z + face.z));
            foreach (var side in Sides) Include((pos.x + side.x, pos.y - 1, pos.z + side.z));
        }

        (Chunk? chunk, Dictionary<(int, int, int), Block> blocks) Load((int, int, int) key)
        {
            if (chunks.TryGetValue(key, out var cached)) return cached;
            var chunk = context.Chunks.FirstOrDefault(value =>
                value.X == key.Item1 && value.Y == key.Item2 && value.Z == key.Item3);
            var blocks = new Dictionary<(int, int, int), Block>();
            if (chunk != null && bounds.TryGetValue(key, out var b))
                foreach (var block in context.Blocks.Where(value =>
                    EF.Property<int?>(value, "ChunkId") == chunk.Id &&
                    value.X >= b.minX && value.X <= b.maxX &&
                    value.Y >= b.minY && value.Y <= b.maxY &&
                    value.Z >= b.minZ && value.Z <= b.maxZ))
                    blocks.TryAdd((block.X, block.Y, block.Z), block);
            return chunks[key] = (chunk, blocks);
        }

        Block? Find((int x, int y, int z) pos)
        {
            var key = ChunkOf(pos);
            var local = Local(pos, key);
            return Load(key).blocks.GetValueOrDefault(local);
        }

        void ExposeNeighbors((int x, int y, int z) pos)
        {
            foreach (var face in Faces)
            {
                var adjacentPos = (pos.x + face.x, pos.y + face.y, pos.z + face.z);
                var adjacent = Find(adjacentPos);
                if (adjacent == null || adjacent.Surface || !registry.IsSolid(adjacent.Type)) continue;
                adjacent.Surface = true;
                updates.Add(new(adjacentPos.Item1, adjacentPos.Item2, adjacentPos.Item3, adjacent.Type, adjacent.Health));
            }
        }

        try
        {
            int count = Math.Min(CellsPerTick, queue.Count);
            for (int i = 0; i < count; i++)
            {
                var pos = queue.Dequeue();
                queued.Remove(pos);
                processed.Add(pos);
                var key = ChunkOf(pos);
                if (!activeChunk(key)) continue;
                var (chunk, blocks) = Load(key);
                if (chunk == null) continue;
                var local = Local(pos, key);
                blocks.TryGetValue(local, out var current);
                BlockDefinition? currentFluid = null;
                if (current != null)
                {
                    if (!registry.TryGetFluid(current.Type, out currentFluid, out int currentLevel)) continue;
                    if (currentLevel == 0) { ExposeNeighbors(pos); continue; }
                }

                var neighbors = new List<FluidNeighbor<BlockDefinition>>(5);
                void Consider((int x, int y, int z) neighborPosition, bool downward)
                {
                    if (!activeChunk(ChunkOf(neighborPosition))) return;
                    var neighbor = Find(neighborPosition);
                    if (neighbor == null || !registry.TryGetFluid(neighbor.Type, out var fluid, out int level)) return;
                    neighbors.Add(new(fluid, level, fluid.FlowBlockTypes!.Count, downward));
                }

                Consider((pos.x, pos.y + 1, pos.z), true);
                foreach (var side in Sides)
                {
                    var sidePos = (pos.x + side.x, pos.y, pos.z + side.z);
                    var support = Find((sidePos.Item1, sidePos.Item2 - 1, sidePos.Item3));
                    if (support != null && registry.IsSolid(support.Type)) Consider(sidePos, false);
                }
                var best = FluidFlow.Evaluate(currentFluid, neighbors);
                var bestFluid = best?.Fluid;
                string? desired = best.HasValue ? bestFluid!.FlowBlockTypes![best.Value.Level - 1] : null;
                if (current?.Type == desired) continue;
                if (current != null)
                {
                    context.Blocks.Remove(current);
                    blocks.Remove(local);
                }
                if (desired != null)
                {
                    var block = new Block { X = (byte)local.Item1, Y = (byte)local.Item2, Z = (byte)local.Item3,
                        Type = desired, Health = bestFluid!.MaxHealth, Surface = true, Opaque = false };
                    context.Blocks.Add(block);
                    context.Entry(block).Property("ChunkId").CurrentValue = chunk.Id;
                    blocks.Add(local, block);
                    // Snapshots omit buried solids, so expose any solid face bordering water.
                    ExposeNeighbors(pos);
                }
                updates.Add(new(pos.x, pos.y, pos.z, desired ?? "", desired == null ? 0 : bestFluid!.MaxHealth));
                changed.Add(pos);
                invalidated.Add(key);
            }
            context.SaveChanges();
        }
        catch
        {
            foreach (var pos in processed) Enqueue(pos);
            throw;
        }
        foreach (var key in invalidated) invalidateGeometry(key.Item1, key.Item2, key.Item3);
        foreach (var update in updates) broadcast(ChunkOf((update.X, update.Y, update.Z)), update);
        foreach (var pos in changed)
        {
            Changed(pos);
        }
    }

    private static (int, int, int) ChunkOf((int x, int y, int z) pos) =>
        ((int)Math.Floor((double)pos.x / WorldSettings.ChunkSize),
         (int)Math.Floor((double)pos.y / WorldSettings.ChunkSize),
         (int)Math.Floor((double)pos.z / WorldSettings.ChunkSize));

    private static (int, int, int) Local((int x, int y, int z) pos, (int, int, int) chunk) =>
        (pos.x - chunk.Item1 * WorldSettings.ChunkSize, pos.y - chunk.Item2 * WorldSettings.ChunkSize,
         pos.z - chunk.Item3 * WorldSettings.ChunkSize);
}
