namespace ModForge.Core.Network;

public static class EntityProtocol
{
    public const byte State = 20;
    public const byte Removal = 21;
    public const byte Sheep = 1;
    public const float WorldLimit = 10_000_000;
}

public sealed class EntityStateData : NetworkData
{
    public long Id { get; set; }
    public byte Kind { get; set; }
    public float PositionX { get; set; }
    public float PositionY { get; set; }
    public float PositionZ { get; set; }
}

public sealed class EntityRemovalData : NetworkData
{
    public long Id { get; set; }
}