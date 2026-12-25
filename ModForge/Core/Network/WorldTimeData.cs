namespace ModForge.Core.Network;

public class WorldTimeData : NetworkData
{
    public const byte PacketCode = 7;

    public double NormalizedTime { get; set; }
    public double DayLengthSeconds { get; set; }
}