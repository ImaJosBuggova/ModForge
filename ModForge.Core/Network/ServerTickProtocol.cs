namespace ModForge.Core.Network;

public static class ServerTickProtocol
{
    public const byte Code = 33;
    public const int MinTicksPerSecond = 1;
    public const int MaxTicksPerSecond = 120;
    public const int PayloadSize = 1;

    public static byte[] Write(int ticksPerSecond)
    {
        if (ticksPerSecond is < MinTicksPerSecond or > MaxTicksPerSecond)
            throw new ArgumentOutOfRangeException(nameof(ticksPerSecond));
        return [(byte)ticksPerSecond];
    }

    public static bool TryRead(byte[] data, out int ticksPerSecond)
    {
        ticksPerSecond = 0;
        if (data == null || data.Length != PayloadSize ||
            data[0] is < MinTicksPerSecond or > MaxTicksPerSecond)
            return false;
        ticksPerSecond = data[0];
        return true;
    }
}
