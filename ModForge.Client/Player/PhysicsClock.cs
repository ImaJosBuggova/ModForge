using System;

namespace ModForge.Client.Entities;

internal sealed class PhysicsClock
{
    internal const double Step = 1.0 / 30.0;
    private const int MaxSteps = 8;
    private double accumulator;

    internal float Alpha => (float)(accumulator / Step);

    internal void Advance(double elapsed)
    {
        if (double.IsFinite(elapsed) && elapsed > 0)
            accumulator = Math.Min(accumulator + elapsed, Step * MaxSteps);
    }

    internal bool TakeStep()
    {
        if (accumulator + 1e-10 < Step) return false;
        accumulator = Math.Max(0, accumulator - Step);
        return true;
    }

    internal void Reset() => accumulator = 0;
}
