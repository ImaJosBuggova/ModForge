using System.Buffers.Binary;

namespace ModForge.Core.Network;

public static class ChunkBatchProtocol
{
    public const byte RequestCode = 27;
    public const byte ResponseCode = 27;
    public const byte AreaCode = 28;
    public const byte EmptyChunksCode = 31;
    public const byte AreaProgressCode = 32;
    public const int MaxChunks = 8;
    private const int CoordinateBytes = 3 * sizeof(int);
    public const int MaxEmptyChunks = ushort.MaxValue / CoordinateBytes;

    public static byte[] WriteEmptyChunks(IReadOnlyList<(int x, int y, int z)> chunks)
    {
        if (chunks.Count is < 1 or > MaxEmptyChunks) throw new ArgumentOutOfRangeException(nameof(chunks));
        var data = new byte[chunks.Count * CoordinateBytes];
        for (int i = 0; i < chunks.Count; i++)
        {
            int offset = i * CoordinateBytes;
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset), chunks[i].x);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset + 4), chunks[i].y);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset + 8), chunks[i].z);
        }
        return data;
    }

    public static bool TryReadEmptyChunks(ReadOnlySpan<byte> data, out (int x, int y, int z)[] chunks)
    {
        chunks = [];
        if (data.Length == 0 || data.Length > ushort.MaxValue || data.Length % CoordinateBytes != 0) return false;
        var result = new (int x, int y, int z)[data.Length / CoordinateBytes];
        for (int i = 0; i < result.Length; i++)
        {
            int offset = i * CoordinateBytes;
            result[i] = (BinaryPrimitives.ReadInt32LittleEndian(data[offset..]),
                BinaryPrimitives.ReadInt32LittleEndian(data[(offset + 4)..]),
                BinaryPrimitives.ReadInt32LittleEndian(data[(offset + 8)..]));
        }
        chunks = result;
        return true;
    }

    public static byte[] WriteAreaRequest(int id, int x, int y, int z, int radius)
    {
        var data = new byte[5 * sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(data, id);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), x);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), y);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(12), z);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(16), radius);
        return data;
    }

    public static bool TryReadAreaRequest(ReadOnlySpan<byte> data, out int id, out int x,
        out int y, out int z, out int radius)
    {
        id = x = y = z = radius = 0;
        if (data.Length != 5 * sizeof(int)) return false;
        id = BinaryPrimitives.ReadInt32LittleEndian(data);
        x = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
        y = BinaryPrimitives.ReadInt32LittleEndian(data[8..]);
        z = BinaryPrimitives.ReadInt32LittleEndian(data[12..]);
        radius = BinaryPrimitives.ReadInt32LittleEndian(data[16..]);
        return radius >= WorldSettings.MinRenderDistance && radius <= WorldSettings.MaxRenderDistance;
    }

    public static byte[] WriteRequest(IReadOnlyList<ChunkRequestData> chunks)
    {
        if (chunks.Count is < 1 or > MaxChunks) throw new ArgumentOutOfRangeException(nameof(chunks));
        var data = new byte[1 + chunks.Count * CoordinateBytes];
        data[0] = (byte)chunks.Count;
        for (int i = 0; i < chunks.Count; i++)
        {
            int offset = 1 + i * CoordinateBytes;
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset), chunks[i].X);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset + 4), chunks[i].Y);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset + 8), chunks[i].Z);
        }
        return data;
    }

    public static bool TryReadRequest(ReadOnlySpan<byte> data, out ChunkRequestData[] chunks)
    {
        chunks = [];
        if (data.Length < 1 || data[0] is 0 or > MaxChunks || data.Length != 1 + data[0] * CoordinateBytes)
            return false;
        chunks = new ChunkRequestData[data[0]];
        for (int i = 0; i < chunks.Length; i++)
        {
            int offset = 1 + i * CoordinateBytes;
            chunks[i] = new ChunkRequestData
            {
                X = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]),
                Y = BinaryPrimitives.ReadInt32LittleEndian(data[(offset + 4)..]),
                Z = BinaryPrimitives.ReadInt32LittleEndian(data[(offset + 8)..])
            };
        }
        return true;
    }

    public static byte[] WriteResponse(IReadOnlyList<byte[]> chunks)
    {
        if (chunks.Count is < 1 or > MaxChunks) throw new ArgumentOutOfRangeException(nameof(chunks));
        int length = 1;
        foreach (var chunk in chunks) length = checked(length + sizeof(int) + chunk.Length);
        if (length > ushort.MaxValue) throw new ArgumentOutOfRangeException(nameof(chunks));
        var data = new byte[length];
        data[0] = (byte)chunks.Count;
        int offset = 1;
        foreach (var chunk in chunks)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset), chunk.Length);
            offset += sizeof(int);
            chunk.CopyTo(data, offset);
            offset += chunk.Length;
        }
        return data;
    }

    public static bool TryReadResponse(ReadOnlySpan<byte> data, out byte[][] chunks)
    {
        chunks = [];
        if (data.Length < 1 || data[0] is 0 or > MaxChunks) return false;
        var result = new byte[data[0]][];
        int offset = 1;
        for (int i = 0; i < result.Length; i++)
        {
            if (data.Length - offset < sizeof(int)) return false;
            int length = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
            offset += sizeof(int);
            if (length <= 0 || length > data.Length - offset) return false;
            result[i] = data.Slice(offset, length).ToArray();
            offset += length;
        }
        if (offset != data.Length) return false;
        chunks = result;
        return true;
    }
}
