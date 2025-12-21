using System.Net.Sockets;

namespace ModForge.Core;

public static class Extensions
{
    public static void SendPacket(this NetworkStream stream, KeyValuePair<byte, byte[]> packet)
    {
        stream.WriteByte(packet.Key);
        stream.Write(BitConverter.GetBytes((ushort)packet.Value.Length), 0, 2);
        stream.Write(packet.Value, 0, packet.Value.Length);
        //stream.Write(packet.Value);
    }

    public static KeyValuePair<byte, byte[]>? HandlePacket(this NetworkStream stream)
    {
        byte[]? key = readExact(stream, 1);
        if (key == null) return null;

        byte[]? length = readExact(stream, 2);
        if (length == null) return null;

        byte[]? value = readExact(stream, BitConverter.ToUInt16(length));
        if (value == null) return null;

        return new KeyValuePair<byte, byte[]>(key[0], value);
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