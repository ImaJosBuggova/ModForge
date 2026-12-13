namespace ModForge.Core.Network;

public sealed class WeatherData : NetworkData
{
    public const byte PacketCode = 9;
    public const int MaxTypeLength = 64;
    public const string Clear = "clear";
    public const string Rain = "rain";

    public string Type { get; set; } = Clear;

    public static bool IsValidType(string? type) =>
        type is { Length: > 0 and <= MaxTypeLength } &&
        type.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-' or '.' or ':');
}