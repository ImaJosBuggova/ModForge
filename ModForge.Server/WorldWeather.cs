using System.Reflection;
using System.Text.Json;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Server;

public abstract class WeatherType
{
    public abstract string Id { get; }
}

public sealed class WorldWeather
{
    private static readonly Dictionary<string, WeatherType> types = new(StringComparer.Ordinal);
    private readonly string path;
    private string current;

    public string Current
    {
        get { lock (Server.SyncRoot) return current; }
    }

    public static IEnumerable<string> RegisteredTypes => types.Keys.OrderBy(id => id, StringComparer.Ordinal).ToArray();

    static WorldWeather()
    {
        Register(new BuiltInWeather(WeatherData.Clear));
        Register(new BuiltInWeather(WeatherData.Rain));
    }

    public static void Register(WeatherType weather)
    {
        ArgumentNullException.ThrowIfNull(weather);
        string id = weather.Id;
        if (!WeatherData.IsValidType(id))
            throw new ArgumentException("Weather IDs must be 1-64 lowercase ASCII letters, digits, or _-.: characters.", nameof(weather));
        if (!types.TryAdd(id, weather))
            throw new InvalidOperationException($"Weather type '{id}' is already registered.");
    }

    public static void RegisterLoadedMods()
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies().Where(assembly => !assembly.IsDynamic && assembly != typeof(WorldWeather).Assembly))
        {
            Type[] available;
            try { available = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException exception) { available = exception.Types.OfType<Type>().ToArray(); }
            foreach (var type in available.Where(type => type.IsClass && !type.IsAbstract && type.IsSubclassOf(typeof(WeatherType)) && type.GetConstructor(Type.EmptyTypes) != null))
                Register((WeatherType)Activator.CreateInstance(type)!);
        }
    }

    public WorldWeather(DirectoryInfo saveDirectory)
    {
        path = Path.Combine(saveDirectory.FullName, "weather.json");
        current = File.Exists(path) ? JsonSerializer.Deserialize<string>(File.ReadAllText(path)) ?? "" : WeatherData.Clear;
        if (!types.ContainsKey(current))
            throw new InvalidDataException($"Saved weather type '{current}' is not registered. Install its server mod before opening this world.");
    }

    public bool Set(string type)
    {
        lock (Server.SyncRoot)
        {
            if (!types.ContainsKey(type)) return false;
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(type));
            File.Move(temporary, path, true);
            current = type;
            foreach (var player in Server.Players.Keys.Where(player => player.Player != null && player.Connected))
                SendTo(player);
            return true;
        }
    }

    public void SendTo(NetworkPlayer player)
    {
        var packet = new NetworkPacket(WeatherData.PacketCode, new WeatherData { Type = Current }.Serialize());
        try { player.Stream.SendPacket(packet); }
        catch (IOException exception) { Console.WriteLine($"Weather sync to player {player.Id} failed: {exception.Message}"); }
        catch (ObjectDisposedException exception) { Console.WriteLine($"Weather sync to player {player.Id} failed: {exception.Message}"); }
    }

    private sealed class BuiltInWeather(string id) : WeatherType
    {
        public override string Id => id;
    }
}