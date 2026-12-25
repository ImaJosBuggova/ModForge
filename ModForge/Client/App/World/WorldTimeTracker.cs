using System;
using ModForge.Core.Network;

namespace ModForge.Client.App.World;

public sealed class WorldTimeTracker
{
    public bool HasTime { get; private set; }
    public double NormalizedTime { get; private set; } = 0.35;
    private double dayLengthSeconds;
    private double correction;

    public bool Process(NetworkPacket packet)
    {
        if (packet.Code != WorldTimeData.PacketCode) return false;
        if (packet.Data.Length != 2 * sizeof(double)) return true;
        var data = packet.AsType<WorldTimeData>();
        if (!double.IsFinite(data.NormalizedTime) || data.NormalizedTime < 0 || data.NormalizedTime >= 1 ||
            !double.IsFinite(data.DayLengthSeconds) || data.DayLengthSeconds <= 0) return true;
        double difference = data.NormalizedTime - NormalizedTime;
        difference -= Math.Round(difference);
        if (!HasTime || data.DayLengthSeconds != dayLengthSeconds ||
            Math.Abs(difference) * data.DayLengthSeconds > 1)
        {
            NormalizedTime = data.NormalizedTime;
            correction = 0;
        }
        else correction = difference;
        dayLengthSeconds = data.DayLengthSeconds;
        HasTime = true;
        return true;
    }

    public void Update(double elapsedSeconds)
    {
        if (HasTime && double.IsFinite(elapsedSeconds) && elapsedSeconds > 0)
        {
            double adjustment = correction * Math.Min(elapsedSeconds / 2, 1);
            correction -= adjustment;
            NormalizedTime = (NormalizedTime + (elapsedSeconds % dayLengthSeconds) / dayLengthSeconds + adjustment + 1) % 1;
        }
    }
}