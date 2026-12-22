namespace ModForge.Core.Network;

public static class ItemDropProtocol
{
    public const byte State = 33;
    public const byte Removal = 34;
}

public sealed class ItemDropStateData : NetworkData
{
    public long Id { get; set; }
    public string ItemId { get; set; } = "";
    public int Count { get; set; }
    public int Durability { get; set; }
    public float PositionX { get; set; }
    public float PositionY { get; set; }
    public float PositionZ { get; set; }
}

public sealed class ItemDropRemovalData : NetworkData
{
    public long Id { get; set; }
}
