using System.Buffers.Binary;
using System.Text;

namespace ModForge.Core.Network;

public readonly record struct BlockInteractionRequest(byte Action, int X, int Y, int Z, byte Face, byte Slot);
public sealed record BlockInteractionUpdate(int X, int Y, int Z, string Type, int Health, bool Surface = true);

public static class BlockInteractionProtocol
{
    public const byte RequestCode = 18;
    public const byte UpdateCode = 19;
    public const byte UnloadCode = 22;
    public const byte PredictedRequestCode = 25;
    public const byte PredictionResultCode = 25;
    public const int RequestSize = 15;
    public const byte Mine = 0;
    public const byte Place = 1;
    public const int MaxCoordinate = 10_000_000;
    public const int MaxTypeBytes = 255;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static bool IsValidBlockType(string type)
    {
        if (string.IsNullOrWhiteSpace(type) || type.Any(char.IsControl)) return false;
        try { return Utf8.GetByteCount(type) <= MaxTypeBytes; }
        catch (EncoderFallbackException) { return false; }
    }

    public static bool TryReadRequest(byte[] data, out BlockInteractionRequest request)
    {
        request = default;
        if (data == null || data.Length != RequestSize || data[0] > Place || data[13] > 5 ||
            data[14] >= InventoryProtocol.StorageSlotCount) return false;
        int x = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(1, 4));
        int y = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(5, 4));
        int z = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(9, 4));
        if (!ValidCoordinate(x) || !ValidCoordinate(y) || !ValidCoordinate(z)) return false;
        request = new(data[0], x, y, z, data[13], data[14]);
        return true;
    }

    public static byte[] WriteRequest(BlockInteractionRequest request)
    {
        var data = new byte[RequestSize];
        data[0] = request.Action;
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(1, 4), request.X);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(5, 4), request.Y);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(9, 4), request.Z);
        data[13] = request.Face;
        data[14] = request.Slot;
        if (!TryReadRequest(data, out _)) throw new ArgumentException("Invalid block request.", nameof(request));
        return data;
    }

    public static byte[] WriteUpdate(BlockInteractionUpdate update)
    {
        if (!ValidCoordinate(update.X) || !ValidCoordinate(update.Y) || !ValidCoordinate(update.Z) ||
            update.Health < 0 || (update.Type.Length == 0) != (update.Health == 0) ||
            (update.Type.Length > 0 && !IsValidBlockType(update.Type)))
            throw new ArgumentException("Invalid block update.", nameof(update));
        byte[] type = Utf8.GetBytes(update.Type);
        var data = new byte[18 + type.Length];
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(0, 4), update.X);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4, 4), update.Y);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8, 4), update.Z);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(12, 4), update.Health);
        data[16] = (byte)type.Length;
        type.CopyTo(data, 17);
        data[^1] = update.Surface ? (byte)1 : (byte)0;
        return data;
    }

    public static bool TryReadUpdate(byte[] data, out BlockInteractionUpdate? update)
    {
        update = null;
        if (data == null || data.Length < 18 || data.Length > 18 + MaxTypeBytes ||
            data[16] != data.Length - 18 || data[^1] > 1) return false;
        try
        {
            var candidate = new BlockInteractionUpdate(BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(0, 4)),
                BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4, 4)),
                BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8, 4)),
                Utf8.GetString(data, 17, data[16]), BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(12, 4)),
                data[^1] == 1);
            WriteUpdate(candidate);
            update = candidate;
            return true;
        }
        catch (ArgumentException) { return false; }
    }

    public static byte[] WritePredictionResult(int id, IReadOnlyList<BlockInteractionUpdate> updates)
    {
        if (updates.Count > 7) throw new ArgumentException("Too many block updates.", nameof(updates));
        var encoded = updates.Select(WriteUpdate).ToArray();
        int length = 4 + encoded.Sum(update => update.Length) + (updates.Count > 1 ? 1 : 0);
        var data = new byte[length];
        BinaryPrimitives.WriteInt32LittleEndian(data, id);
        int offset = 4;
        if (encoded.Length > 0)
        {
            encoded[0].CopyTo(data, offset);
            offset += encoded[0].Length;
            if (encoded.Length > 1)
            {
                data[offset++] = (byte)(encoded.Length - 1);
                for (int i = 1; i < encoded.Length; i++)
                {
                    encoded[i].CopyTo(data, offset);
                    offset += encoded[i].Length;
                }
            }
        }
        return data;
    }

    public static bool TryReadPredictionResult(byte[] data, out int id, out BlockInteractionUpdate[] updates)
    {
        id = 0;
        updates = [];
        if (data == null || data.Length < 4) return false;
        id = BinaryPrimitives.ReadInt32LittleEndian(data);
        if (data.Length == 4) return true;
        int offset = 4;
        var result = new List<BlockInteractionUpdate>(7);
        bool ReadOne()
        {
            if (data.Length - offset < 18) return false;
            int length = 18 + data[offset + 16];
            if (length > data.Length - offset ||
                !TryReadUpdate(data.AsSpan(offset, length).ToArray(), out var update)) return false;
            result.Add(update!);
            offset += length;
            return true;
        }
        if (!ReadOne()) return false;
        if (offset < data.Length)
        {
            int count = data[offset++];
            if (count is < 1 or > 6) return false;
            for (int i = 0; i < count; i++)
                if (!ReadOne()) return false;
        }
        if (offset != data.Length) return false;
        updates = result.ToArray();
        return true;
    }

    private static bool ValidCoordinate(int value) => value >= -MaxCoordinate && value <= MaxCoordinate;
}