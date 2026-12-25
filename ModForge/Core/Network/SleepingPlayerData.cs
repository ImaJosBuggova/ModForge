namespace ModForge.Core.Network;

public static class SleepingPlayerProtocol
{
    public const byte OpenInventory = 11;
    public const byte State = 12;
    public const byte Removal = 13;
}

public class SleepingPlayerData : NetworkData
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public PlayerTransformData Transform { get; set; } = new();
}

public class SleepingPlayerIdData : NetworkData
{
    public int Id { get; set; }
}