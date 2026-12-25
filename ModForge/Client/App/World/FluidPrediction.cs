using System;
using System.Collections.Generic;
using System.Linq;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Client.App.World;

internal sealed class FluidPrediction(GameScene scene)
{
    private const int MaxPending = 512;
    private const int CellsPerStep = 64;
    private const double StepSeconds = 0.1;
    private const double TimeoutSeconds = 3;
    private static readonly (int x, int y, int z)[] Neighbors =
        [(-1, 0, 0), (1, 0, 0), (0, -1, 0), (0, 1, 0), (0, 0, -1), (0, 0, 1)];
    private static readonly (int x, int z)[] Sides = [(-1, 0), (1, 0), (0, -1), (0, 1)];
    private readonly Queue<(int x, int y, int z)> queue = new();
    private readonly HashSet<(int x, int y, int z)> queued = new();
    private readonly HashSet<(int x, int y, int z)> expired = new();
    private readonly Dictionary<(int x, int y, int z), (string type, double time)> pending = new();
    private double clock;
    private double elapsed;

    public void Changed((int x, int y, int z) position)
    {
        Enqueue(position);
        foreach (var (x, y, z) in Neighbors)
            Enqueue((position.x + x, position.y + y, position.z + z));
        foreach (var (x, z) in Sides)
            Enqueue((position.x + x, position.y + 1, position.z + z));
    }

    public void Activate(Chunk chunk)
    {
        foreach (var block in chunk.OfType<Block>())
            if (block.IsFluid)
                Changed(((int)block.Position.X, (int)block.Position.Y, (int)block.Position.Z));
    }

    public void Confirm(BlockInteractionUpdate update)
    {
        var position = (update.X, update.Y, update.Z);
        pending.Remove(position);
        expired.Remove(position);
        foreach (var (x, y, z) in Neighbors)
            expired.Remove((position.X + x, position.Y + y, position.Z + z));
        foreach (var (x, z) in Sides)
            expired.Remove((position.X + x, position.Y + 1, position.Z + z));
    }

    public void ForgetChunk((int x, int y, int z) chunk)
    {
        static int Index(int value) => (int)Math.Floor((double)value / WorldSettings.ChunkSize);
        bool InChunk((int x, int y, int z) p) => (Index(p.x), Index(p.y), Index(p.z)) == chunk;
        foreach (var position in pending.Keys.Where(InChunk).ToArray()) pending.Remove(position);
        expired.RemoveWhere(InChunk);
    }

    public void TrimQueue(Func<(int x, int y, int z), bool> keepChunk)
    {
        int count = queue.Count;
        for (int i = 0; i < count; i++)
        {
            var position = queue.Dequeue();
            var chunk = GameScene.ChunkPosition(new(position.x, position.y, position.z));
            if (keepChunk(chunk)) queue.Enqueue(position);
            else queued.Remove(position);
        }
    }

    public void Update(double delta)
    {
        if (!double.IsFinite(delta) || delta <= 0) return;
        clock += delta;
        elapsed += delta;
        foreach (var (position, prediction) in pending.ToArray())
        {
            if (clock - prediction.time < TimeoutSeconds) continue;
            if (scene.BlockPredictions.HasPending(position)) continue;
            pending.Remove(position);
            expired.Add(position);
            var block = scene.GetChunkBlock(position);
            if (block?.GetType().FullName == prediction.type)
                scene.ApplyBlockUpdate(new(position.x, position.y, position.z, "", 0));
        }
        if (elapsed < StepSeconds) return;
        elapsed %= StepSeconds;
        int count = Math.Min(CellsPerStep, queue.Count);
        for (int i = 0; i < count; i++)
        {
            if (pending.Count >= MaxPending) break;
            var position = queue.Dequeue();
            queued.Remove(position);
            if (!scene.IsWithinUpdateDistance(new(position.x, position.y, position.z))) continue;
            if (expired.Contains(position) ||
                !scene.IsChunkInitialized(position) || scene.GetChunkBlock(position) != null ||
                scene.BlockPredictions.HasPending(position)) continue;

            var candidates = new List<FluidNeighbor<string>>(5);
            var types = new Dictionary<string, IFluidBlock>(StringComparer.Ordinal);
            void Consider((int x, int y, int z) neighbor, bool downward)
            {
                if (!scene.IsChunkInitialized(neighbor) || scene.GetChunkBlock(neighbor) is not IFluidBlock fluid) return;
                candidates.Add(new(fluid.FluidId, fluid.FlowLevel, fluid.MaxFlowLevel, downward));
                types.TryAdd(fluid.FluidId, fluid);
            }
            Consider((position.x, position.y + 1, position.z), true);
            foreach (var (x, z) in Sides)
            {
                var side = (position.x + x, position.y, position.z + z);
                var below = (side.Item1, side.Item2 - 1, side.Item3);
                if (scene.IsChunkInitialized(below) && scene.GetChunkBlock(below)?.IsSolid == true)
                    Consider(side, false);
            }
            var result = FluidFlow.Evaluate<string>(null, candidates);
            if (!result.HasValue) continue;
            var type = types[result.Value.Fluid].FlowBlockType(result.Value.Level);
            if (type == null || !typeof(Block).IsAssignableFrom(type) || type.IsAbstract ||
                type.FullName == null || type.GetConstructor([typeof(GameObject)]) == null)
                throw new InvalidOperationException($"Fluid '{result.Value.Fluid}' returned an invalid flow block type.");
            pending.Add(position, (type.FullName, clock));
            scene.ApplyBlockUpdate(new(position.x, position.y, position.z, type.FullName, 20));
        }
    }

    private void Enqueue((int x, int y, int z) position)
    {
        if (Math.Abs((long)position.x) > BlockInteractionProtocol.MaxCoordinate ||
            Math.Abs((long)position.y) > BlockInteractionProtocol.MaxCoordinate ||
            Math.Abs((long)position.z) > BlockInteractionProtocol.MaxCoordinate) return;
        if (!scene.IsWithinUpdateDistance(new(position.x, position.y, position.z))) return;
        if (!scene.IsChunkInitialized(position) || scene.GetChunkBlock(position) != null) return;
        if (queued.Add(position)) queue.Enqueue(position);
    }
}
