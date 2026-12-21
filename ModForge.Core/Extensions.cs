using System.Buffers;
using System.Buffers.Binary;
using System.Net.Sockets;
using ModForge.Core.Network;

namespace ModForge.Core;

public static class Extensions
{
    public static void SendPacket(this NetworkStream stream, NetworkPacket packet)
    {
        if (packet.Data.Length > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(packet), "Packet data exceeds the protocol size limit.");

        int size = 3 + packet.Data.Length;
        byte[]? rented = null;
        Span<byte> bytes = size <= 1024 ? stackalloc byte[size] :
            (rented = ArrayPool<byte>.Shared.Rent(size)).AsSpan(0, size);
        try
        {
            bytes[0] = packet.Code;
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.Slice(1, 2), (ushort)packet.Data.Length);
            packet.Data.CopyTo(bytes[3..]);
            lock (stream) stream.Write(bytes);
        }
        finally { if (rented != null) ArrayPool<byte>.Shared.Return(rented); }
    }

    public static NetworkPacket? HandlePacket(this NetworkStream stream)
    {
        byte[]? key = readExact(stream, 1);
        if (key == null) return null;

        byte[]? length = readExact(stream, 2);
        if (length == null) return null;

        byte[]? value = readExact(stream, BitConverter.ToUInt16(length));
        if (value == null) return null;

        return new (key[0], value);
    }

    static byte[]? readExact(this NetworkStream stream, int count)
    {
        byte[] buffer = new byte[count];
        int offset = 0;

        while (offset < count)
        {
            int read;
            try
            {
                read = stream.Read(buffer, offset, count - offset);
            }
            catch
            {
                return null;
            }

            if (read <= 0)
                return null;

            offset += read;
        }

        return buffer;
    }
}