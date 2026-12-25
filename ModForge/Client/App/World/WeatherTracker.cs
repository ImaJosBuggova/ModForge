using System.Buffers.Binary;
using System.Text;
using ModForge.Core.Network;

namespace ModForge.Client.App.World;

public sealed class WeatherTracker
{
    public bool HasWeather { get; private set; }
    public string Type { get; private set; } = WeatherData.Clear;

    public bool Process(NetworkPacket packet)
    {
        if (packet.Code != WeatherData.PacketCode) return false;
        if (packet.Data.Length < sizeof(int)) return true;
        int length = BinaryPrimitives.ReadInt32LittleEndian(packet.Data);
        if (length <= 0 || length > WeatherData.MaxTypeLength || packet.Data.Length != sizeof(int) + length)
            return true;
        string type = Encoding.ASCII.GetString(packet.Data, sizeof(int), length);
        if (!WeatherData.IsValidType(type)) return true;
        Type = type;
        HasWeather = true;
        return true;
    }
}