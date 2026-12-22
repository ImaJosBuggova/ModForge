using System.Buffers.Binary;
using System.Text;

namespace ModForge.Core.Network;

public sealed record InventorySlot(string ItemId, int Count, int? Durability = null);

public sealed record InventoryState(int PlayerId, bool ReadOnly, InventorySlot?[] Slots);

public enum EquipmentKind { Helmet, Chest, Legs, Boots, Necklace, Ring }

public static class InventoryProtocol
{
    public const byte StateCode = 10;
    public const byte OperationCode = 10;
    public const byte InspectCode = 11;
    public const byte PredictedOperationCode = 29;
    public const byte Swap = 1;
    public const byte Transfer = 2;
    public const byte Drop = 3;
    public const byte Outside = byte.MaxValue;
    public const int StorageSlotCount = 30;
    public const int EquipmentSlotCount = 7;
    public const int SlotCount = StorageSlotCount + EquipmentSlotCount;
    public const int MaxItemIdBytes = 128;
    public const int MaxStack = 9999;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static EquipmentKind? EquipmentAt(int slot) => slot switch
    {
        30 => EquipmentKind.Helmet, 31 => EquipmentKind.Chest, 32 => EquipmentKind.Legs,
        33 => EquipmentKind.Boots, 34 => EquipmentKind.Necklace,
        35 or 36 => EquipmentKind.Ring, _ => null
    };

    public static bool IsValidItem(InventorySlot item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.ItemId) || item.ItemId.Any(char.IsControl) ||
            item.Count < 1 || item.Count > MaxStack ||
            (item.Durability.HasValue && (item.Durability <= 0 || item.Count != 1))) return false;
        try { return Utf8.GetByteCount(item.ItemId) <= MaxItemIdBytes; }
        catch (EncoderFallbackException) { return false; }
    }

    public static byte[] Serialize(InventoryState state)
    {
        if (state.PlayerId <= 0 || state.Slots.Length != SlotCount)
            throw new ArgumentException("Invalid inventory state.", nameof(state));
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Utf8, true);
        writer.Write(state.PlayerId);
        writer.Write((byte)(state.ReadOnly ? 1 : 0));
        writer.Write((byte)state.Slots.Count(slot => slot != null));
        for (int index = 0; index < SlotCount; index++)
        {
            var slot = state.Slots[index];
            if (slot == null) continue;
            if (!IsValidItem(slot)) throw new ArgumentException("Invalid inventory slot.", nameof(state));
            byte[] id = Utf8.GetBytes(slot.ItemId);
            writer.Write((byte)index);
            writer.Write(slot.Count);
            writer.Write((byte)id.Length);
            writer.Write(id);
        }
        var durable = state.Slots.Select((slot, index) => (slot, index))
            .Where(entry => entry.slot?.Durability != null).ToArray();
        if (durable.Length > 0)
        {
            writer.Write((byte)durable.Length);
            foreach (var (slot, index) in durable)
            {
                writer.Write((byte)index);
                writer.Write(slot!.Durability!.Value);
            }
        }
        return stream.ToArray();
    }

    public static bool TryDeserialize(byte[] data, out InventoryState? state)
    {
        state = null;
        if (data == null || data.Length < 6 || data.Length > 7 + SlotCount * (11 + MaxItemIdBytes)) return false;
        int playerId = BinaryPrimitives.ReadInt32LittleEndian(data);
        int readOnly = data[4], count = data[5], offset = 6;
        if (playerId <= 0 || readOnly > 1 || count > SlotCount) return false;
        var slots = new InventorySlot?[SlotCount];
        try
        {
            for (int index = 0; index < count; index++)
            {
                if (offset + 6 > data.Length) return false;
                int slot = data[offset++];
                int quantity = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset, 4));
                offset += 4;
                int length = data[offset++];
                if (slot >= SlotCount || slots[slot] != null || quantity < 1 || quantity > MaxStack ||
                    length < 1 || length > MaxItemIdBytes || offset + length > data.Length) return false;
                string itemId = Utf8.GetString(data, offset, length);
                if (string.IsNullOrWhiteSpace(itemId) || itemId.Any(char.IsControl)) return false;
                slots[slot] = new InventorySlot(itemId, quantity);
                offset += length;
            }
        }
        catch (DecoderFallbackException) { return false; }
        if (offset < data.Length)
        {
            int durableCount = data[offset++];
            if (durableCount == 0 || durableCount > count || data.Length - offset != durableCount * 5) return false;
            for (int i = 0; i < durableCount; i++)
            {
                int slot = data[offset++];
                int durability = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset, 4));
                offset += 4;
                if (slot >= SlotCount || slots[slot] is not { Count: 1, Durability: null } entry || durability <= 0)
                    return false;
                slots[slot] = entry with { Durability = durability };
            }
        }
        state = new InventoryState(playerId, readOnly == 1, slots);
        return true;
    }

    public static byte[] InspectRequest(int playerId)
    {
        if (playerId <= 0) throw new ArgumentOutOfRangeException(nameof(playerId));
        var data = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(data, playerId);
        return data;
    }

    public static byte[] PredictedSwap(int requestId, byte source, byte destination, InventoryState state)
    {
        if (requestId <= 0 || source >= SlotCount || destination >= SlotCount || source == destination ||
            state.ReadOnly || state.Slots.Length != SlotCount)
            throw new ArgumentOutOfRangeException(nameof(requestId), "Invalid inventory operation.");
        var expectedSlots = new InventorySlot?[SlotCount];
        expectedSlots[source] = state.Slots[source];
        expectedSlots[destination] = state.Slots[destination];
        byte[] expected = Serialize(state with { Slots = expectedSlots });
        var data = new byte[7 + expected.Length];
        data[0] = Swap;
        data[1] = source;
        data[2] = destination;
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(3), requestId);
        expected.CopyTo(data, 7);
        return data;
    }

    public static bool TryReadPredictedSwap(byte[] data, out int requestId, out byte source, out byte destination,
        out InventoryState? expected)
    {
        requestId = 0;
        source = destination = 0;
        expected = null;
        if (data == null || data.Length < 13 || data.Length > 14 + SlotCount * (11 + MaxItemIdBytes) ||
            data[0] != Swap || data[1] >= SlotCount || data[2] >= SlotCount || data[1] == data[2]) return false;
        requestId = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(3));
        source = data[1];
        destination = data[2];
        if (requestId <= 0 || !TryDeserialize(data[7..], out expected) || expected!.ReadOnly) return false;
        for (int i = 0; i < SlotCount; i++)
            if (i != source && i != destination && expected.Slots[i] != null) return false;
        return true;
    }

    public static byte[] PredictedTransfer(int requestId, byte source, byte destination, int count, InventoryState state)
    {
        bool drop = destination == Outside;
        if (requestId <= 0 || source >= SlotCount || (!drop && (destination >= SlotCount || source == destination)) ||
            count <= 0 || state.ReadOnly || state.Slots.Length != SlotCount)
            throw new ArgumentOutOfRangeException(nameof(requestId), "Invalid inventory transfer.");
        var expectedSlots = new InventorySlot?[SlotCount];
        expectedSlots[source] = state.Slots[source];
        if (!drop) expectedSlots[destination] = state.Slots[destination];
        byte[] expected = Serialize(state with { Slots = expectedSlots });
        var data = new byte[11 + expected.Length];
        data[0] = drop ? Drop : Transfer;
        data[1] = source;
        data[2] = destination;
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(3), requestId);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(7), count);
        expected.CopyTo(data, 11);
        return data;
    }

    public static bool TryReadPredictedTransfer(byte[] data, out int requestId, out byte source,
        out byte destination, out int count, out InventoryState? expected)
    {
        requestId = count = 0;
        source = destination = 0;
        expected = null;
        if (data == null || data.Length < 17 || data.Length > 18 + SlotCount * (11 + MaxItemIdBytes) ||
            data[1] >= SlotCount || !((data[0] == Drop && data[2] == Outside) ||
                (data[0] == Transfer && data[2] < SlotCount && data[1] != data[2]))) return false;
        requestId = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(3));
        count = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(7));
        source = data[1];
        destination = data[2];
        if (requestId <= 0 || count <= 0 || !TryDeserialize(data[11..], out expected) || expected!.ReadOnly)
            return false;
        for (int i = 0; i < SlotCount; i++)
            if (i != source && i != destination && expected.Slots[i] != null) return false;
        return true;
    }

    public static bool ApplyTransfer(InventorySlot?[] slots, int source, int destination, int count)
    {
        if (source < 0 || source >= SlotCount || count <= 0 || slots[source] is not { } item ||
            count > item.Count || (destination != Outside && (destination < 0 || destination >= SlotCount || source == destination)))
            return false;
        if (destination != Outside)
        {
            var target = slots[destination];
            if (target != null && (target.ItemId != item.ItemId || target.Durability != null || item.Durability != null ||
                                   target.Count + count > MaxStack)) return false;
            slots[destination] = target == null ? item with { Count = count } : target with { Count = target.Count + count };
        }
        slots[source] = count == item.Count ? null : item with { Count = item.Count - count };
        return true;
    }

    public static byte[] PredictedResult(int requestId, InventoryState state)
    {
        if (requestId <= 0 || state.ReadOnly) throw new ArgumentException("Invalid inventory result.");
        byte[] snapshot = Serialize(state);
        var data = new byte[sizeof(int) + snapshot.Length];
        BinaryPrimitives.WriteInt32LittleEndian(data, requestId);
        snapshot.CopyTo(data, sizeof(int));
        return data;
    }

    public static bool TryReadPredictedResult(byte[] data, out int requestId, out InventoryState? state)
    {
        requestId = 0;
        state = null;
        if (data == null || data.Length < 10 || data.Length > 11 + SlotCount * (11 + MaxItemIdBytes))
            return false;
        requestId = BinaryPrimitives.ReadInt32LittleEndian(data);
        return requestId > 0 && TryDeserialize(data[sizeof(int)..], out state) && state is { ReadOnly: false };
    }
}