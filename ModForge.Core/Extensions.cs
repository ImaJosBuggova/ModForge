using System.Net.Sockets;
using ModForge.Core.Network;

namespace ModForge.Core;

public static class Extensions
{
    public static void SendPacket(this NetworkStream stream, NetworkPacket packet)
    {
        if (packet.Data.Length > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(packet), "Packet data exceeds the protocol size limit.");

        lock (stream)
        {
            stream.WriteByte(packet.Code);
            stream.Write(BitConverter.GetBytes((ushort)packet.Data.Length), 0, 2);
            stream.Write(packet.Data, 0, packet.Data.Length);
        }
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