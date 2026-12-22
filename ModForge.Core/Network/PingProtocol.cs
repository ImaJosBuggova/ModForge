namespace ModForge.Core.Network;

public static class PingProtocol
{
    public const byte Code = 30;
    public const int PayloadSize = sizeof(long);
}
