using System;

namespace ModForge.Client;

internal sealed class FrameScheduler
{
    private const int MaxCatchUpUpdates = 8;
    private double updateElapsed;
    private double frameElapsed;

    internal double UpdateRemainder => updateElapsed;

    internal (int updates, double updateStep, bool draw, double wait) Advance(double elapsed, int ups, int fps)
    {
        double updateStep = 1.0 / ups;
        double frameStep = 1.0 / fps;
        if (double.IsFinite(elapsed) && elapsed > 0)
        {
            updateElapsed = Math.Min(updateElapsed + elapsed, updateStep * MaxCatchUpUpdates);
            frameElapsed = Math.Min(frameElapsed + elapsed, frameStep * 2);
        }
        int updates = Math.Min(MaxCatchUpUpdates, (int)((updateElapsed + 1e-10) / updateStep));
        updateElapsed = Math.Max(0, updateElapsed - updates * updateStep);
        bool draw = frameElapsed + 1e-10 >= frameStep;
        if (draw) frameElapsed = Math.Max(0, frameElapsed - frameStep);
        return (updates, updateStep, draw,
            Math.Max(0, Math.Min(updateStep - updateElapsed, frameStep - frameElapsed)));
    }
}
