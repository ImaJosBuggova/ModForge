using System;
using System.Collections.Generic;

namespace ModForge.Core;

public readonly record struct FluidNeighbor<T>(T Fluid, int Level, int MaxLevel, bool Downward) where T : class;
public readonly record struct FluidState<T>(T Fluid, int Level) where T : class;

public static class FluidFlow
{
    public static int NextLevel(int level, bool downward) => downward ? Math.Max(1, level) : level + 1;

    public static FluidState<T>? Evaluate<T>(T? currentFluid, IReadOnlyList<FluidNeighbor<T>> neighbors) where T : class
    {
        FluidState<T>? best = null;
        foreach (var neighbor in neighbors)
        {
            if (neighbor.Fluid == null || neighbor.MaxLevel <= 0 ||
                neighbor.Level < 0 || neighbor.Level > neighbor.MaxLevel)
                throw new ArgumentException("Invalid fluid neighbor.", nameof(neighbors));
            if (currentFluid != null && !EqualityComparer<T>.Default.Equals(currentFluid, neighbor.Fluid)) continue;
            if (!neighbor.Downward && neighbor.Level == neighbor.MaxLevel) continue;
            int level = NextLevel(neighbor.Level, neighbor.Downward);
            if (level <= neighbor.MaxLevel && (!best.HasValue || level < best.Value.Level))
                best = new FluidState<T>(neighbor.Fluid, level);
        }
        return best;
    }

    public static float SurfaceHeight(int level, int maxLevel)
    {
        if (maxLevel <= 0 || level < 0 || level > maxLevel)
            throw new ArgumentOutOfRangeException(nameof(level), "Fluid level must be between zero and the maximum level.");
        return 0.875f * ((float)maxLevel + 1f - level) / ((float)maxLevel + 1f);
    }

    public static (float x, float z) Direction(int level, int? west, int? east, int? north, int? south)
    {
        float x = (east ?? level) - (west ?? level);
        float z = (south ?? level) - (north ?? level);
        float length = MathF.Sqrt(x * x + z * z);
        return length > 0 ? (x / length, z / length) : (0f, 0f);
    }
}
