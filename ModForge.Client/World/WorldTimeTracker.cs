using System;
using ModForge.Core.Network;

namespace ModForge.Client.World;

public sealed class WorldTimeTracker
{
    public bool HasTime { get; private set; }
    public double NormalizedTime { get; private set; } = 0.35;
    private double dayLengthSeconds;

    public bool Process(NetworkPacket packet)
    {
        if (packet.Code != WorldTimeData.PacketCode) return false;
        if (packet.Data.Length != 2 * sizeof(double)) return true;
        var data = packet.AsType<WorldTimeData>();
        if (!double.IsFinite(data.NormalizedTime) || data.NormalizedTime < 0 || data.NormalizedTime >= 1 ||
            !double.IsFinite(data.DayLengthSeconds) || data.DayLengthSeconds <= 0) return true;
        NormalizedTime = data.NormalizedTime;
        dayLengthSeconds = data.DayLengthSeconds;
        HasTime = true;
        return true;
    }

    public void Update(double elapsedSeconds)
    {
        if (HasTime && double.IsFinite(elapsedSeconds) && elapsedSeconds > 0)
            NormalizedTime = (NormalizedTime + (elapsedSeconds % dayLengthSeconds) / dayLengthSeconds) % 1;
    }
}