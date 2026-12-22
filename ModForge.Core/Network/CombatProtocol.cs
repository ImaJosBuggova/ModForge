using System.Buffers.Binary;

namespace ModForge.Core.Network;

public static class CombatProtocol
{
    public const byte RequestCode = 14;
    public const byte ArrowEvent = 14;
    public const byte PredictedShotCode = 26;
    public const byte ShotResultCode = 26;
    public const byte Melee = 1;
    public const byte Shoot = 2;
    public const byte Heal = 3;
    public const string Sword = "base:sword";
    public const string Bow = "base:bow";
    public const string Arrow = "base:arrow";
    public const float MeleeRange = 5f;
    public const float BowRange = 25f;

    public static byte[] Request(byte action, byte slot, int targetId)
    {
        byte[] payload = new byte[6];
        payload[0] = action;
        payload[1] = slot;
        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(2), targetId);
        return payload;
    }
}

public sealed class ArrowShotData : NetworkData
{
    public int ShooterId { get; set; }
    public int TargetId { get; set; }
    public float OriginX { get; set; }
    public float OriginY { get; set; }
    public float OriginZ { get; set; }
    public float DirectionX { get; set; }
    public float DirectionY { get; set; }
    public float DirectionZ { get; set; }
}