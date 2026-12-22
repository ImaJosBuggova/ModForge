using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using ModForge.Core.Network;

namespace ModForge.Client.Entities;

// Mutated by GameScene while draining the network queue on the game thread.
public sealed class ItemDropTracker
{
    private readonly Dictionary<long, ItemDropStateData> drops = new();
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public IEnumerable<ItemDropStateData> Drops => drops.Values;
    public int Count => drops.Count;
    public bool TryGet(long id, out ItemDropStateData state) => drops.TryGetValue(id, out state);
    public void Clear() => drops.Clear();

    public bool Process(NetworkPacket packet)
    {
        if (packet.Code == ItemDropProtocol.Removal)
        {
            if (packet.Data.Length == sizeof(long))
                drops.Remove(BinaryPrimitives.ReadInt64LittleEndian(packet.Data));
            return true;
        }
        if (packet.Code != ItemDropProtocol.State) return false;

        // The serialized string has a four-byte byte count, followed by the remaining fixed fields.
        const int fixedLength = sizeof(long) + sizeof(int) * 3 + sizeof(float) * 3;
        if (packet.Data.Length <= fixedLength) return true;
        int idLength = BinaryPrimitives.ReadInt32LittleEndian(packet.Data.AsSpan(sizeof(long)));
        if (idLength <= 0 || idLength != packet.Data.Length - fixedLength) return true;
        try { StrictUtf8.GetCharCount(packet.Data, sizeof(long) + sizeof(int), idLength); }
        catch (DecoderFallbackException) { return true; }

        var state = packet.AsType<ItemDropStateData>();
        if (state.Id <= 0 || state.Durability < 0 ||
            !InventoryProtocol.IsValidItem(new(state.ItemId, state.Count, state.Durability == 0 ? null : state.Durability)) ||
            !ValidCoordinate(state.PositionX) || !ValidCoordinate(state.PositionY) ||
            !ValidCoordinate(state.PositionZ)) return true;
        drops[state.Id] = state;
        return true;
    }

    private static bool ValidCoordinate(float value) =>
        float.IsFinite(value) && Math.Abs(value) <= EntityProtocol.WorldLimit;
}
