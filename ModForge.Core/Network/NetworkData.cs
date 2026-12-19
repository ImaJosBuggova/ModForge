using System.Collections.Concurrent;
using System.Buffers.Binary;
using System.Reflection;
using System.Text;

namespace ModForge.Core.Network;

public interface INetworkData
{
    byte[] Serialize();
    void Deserialize(byte[] data);
}

public abstract class NetworkData : INetworkData
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> OrderedProperties = new();

    public byte[] Serialize()
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms, Encoding.UTF8, true);

        WriteObject(bw, this);

        return ms.ToArray();
    }

    public void Deserialize(byte[] data)
    {
        using var ms = new MemoryStream(data);
        using var br = new BinaryReader(ms, Encoding.UTF8, true);

        ReadObject(br, this);
    }

    // =============================
    // Core recursive logic
    // =============================

    private static void WriteObject(BinaryWriter bw, NetworkData obj)
    {
        foreach (var prop in GetOrderedProperties(obj.GetType()))
        {
            var value = prop.GetValue(obj);
            WriteValue(bw, prop.PropertyType, value);
        }
    }

    private static void ReadObject(BinaryReader br, NetworkData obj)
    {
        foreach (var prop in GetOrderedProperties(obj.GetType()))
        {
            var value = ReadValue(br, prop.PropertyType);
            prop.SetValue(obj, value);
        }
    }

    // =============================
    // Value writers
    // =============================

    private static void WriteValue(BinaryWriter bw, Type type, object? value)
    {
        // Primitive types
        if (type == typeof(byte)) bw.Write((byte)value!);
        else if (type == typeof(bool)) bw.Write((bool)value!);
        else if (type == typeof(short)) bw.Write((short)value!);
        else if (type == typeof(int)) bw.Write((int)value!);
        else if (type == typeof(long)) bw.Write((long)value!);
        else if (type == typeof(float)) bw.Write((float)value!);
        else if (type == typeof(double)) bw.Write((double)value!);

        // String
        else if (type == typeof(string))
        {
            var str = (string?)value ?? "";
            var bytes = Encoding.UTF8.GetBytes(str);
            bw.Write(bytes.Length);
            bw.Write(bytes);
        }

        // Byte array
        else if (type == typeof(byte[]))
        {
            var bytes = (byte[]?)value ?? Array.Empty<byte>();
            bw.Write(bytes.Length);
            bw.Write(bytes);
        }

        // 🔥 Recursive NetworkData
        else if (typeof(NetworkData).IsAssignableFrom(type))
        {
            var obj = (NetworkData?)value ?? (NetworkData)Activator.CreateInstance(type)!;
            WriteObject(bw, obj);
        }

        // Arrays
        else if (type.IsArray)
        {
            var elemType = type.GetElementType()!;
            var arr = (Array?)value ?? Array.CreateInstance(elemType, 0);

            bw.Write(arr.Length);
            foreach (var elem in arr)
                WriteValue(bw, elemType, elem);
        }

        else
        {
            throw new NotSupportedException($"Type {type} is not supported in NetworkData");
        }
    }

    private static object ReadValue(BinaryReader br, Type type)
    {
        if (type == typeof(byte)) return br.ReadByte();
        if (type == typeof(bool)) return br.ReadBoolean();
        if (type == typeof(short)) return br.ReadInt16();
        if (type == typeof(int)) return br.ReadInt32();
        if (type == typeof(long)) return br.ReadInt64();
        if (type == typeof(float)) return br.ReadSingle();
        if (type == typeof(double)) return br.ReadDouble();

        if (type == typeof(string))
        {
            int len = br.ReadInt32();
            return Encoding.UTF8.GetString(br.ReadBytes(len));
        }

        if (type == typeof(byte[]))
        {
            int len = br.ReadInt32();
            return br.ReadBytes(len);
        }

        // 🔥 Recursive NetworkData
        if (typeof(NetworkData).IsAssignableFrom(type))
        {
            var obj = (NetworkData)Activator.CreateInstance(type)!;
            ReadObject(br, obj);
            return obj;
        }

        // Arrays
        if (type.IsArray)
        {
            var elemType = type.GetElementType()!;
            int count = br.ReadInt32();

            var arr = Array.CreateInstance(elemType, count);
            for (int i = 0; i < count; i++)
                arr.SetValue(ReadValue(br, elemType), i);

            return arr;
        }

        throw new NotSupportedException($"Type {type} is not supported in NetworkData");
    }

    // =============================
    // Helpers
    // =============================

    private static PropertyInfo[] GetOrderedProperties(Type type)
    {
        return OrderedProperties.GetOrAdd(type, static current => current
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.CanWrite)
            .OrderBy(p => p.MetadataToken)
            .ToArray());
    }
}
