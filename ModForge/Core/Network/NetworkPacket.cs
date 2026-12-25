namespace ModForge.Core.Network;

public class NetworkPacket(byte code, byte[] data)
{
    public readonly byte Code = code;
    
    public readonly byte[] Data = data;

    public T AsType<T>() where T : NetworkData, new()
    {
        T result = new();
        result.Deserialize(Data);
        return result;
    }
}