using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Server;

public sealed class ServerCommands
{
    private readonly string operatorsPath;
    private readonly HashSet<string> operators;
    private EntityService? entities;
    private Action<NetworkPlayer, Vector3>? teleport;

    public void RegisterEntities(EntityService service, Action<NetworkPlayer, Vector3> teleportPlayer)
    {
        entities = service ?? throw new ArgumentNullException(nameof(service));
        teleport = teleportPlayer ?? throw new ArgumentNullException(nameof(teleportPlayer));
    }

    public ServerCommands(DirectoryInfo saveDirectory)
    {
        operatorsPath = Path.Combine(saveDirectory.FullName, "operators.json");
        operators = File.Exists(operatorsPath)
            ? new HashSet<string>(JsonSerializer.Deserialize<string[]>(File.ReadAllText(operatorsPath)) ?? [], StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
    }

    public void GrantOperator(string username)
    {
        if (operators.Contains(username)) return;
        var updated = operators.Append(username).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        string temporary = operatorsPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(updated, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, operatorsPath, true);
        operators.Add(username);
    }

    public void HandleMessage(NetworkPlayer player, byte[] payload)
    {
        if (player.Player == null) return;
        if (payload.Length == 0 || payload.Length > ChatProtocol.MaxMessageBytes)
        {
            Reply(player, "Message is empty or too long.");
            return;
        }
        string message;
        try { message = new UTF8Encoding(false, true).GetString(payload).Trim(); }
        catch (DecoderFallbackException) { Reply(player, "Invalid message encoding."); return; }
        if (message.Length == 0 || message.Any(char.IsControl))
        {
            Reply(player, "Message contains invalid characters.");
            return;
        }
        if (message.StartsWith('/')) Execute(message, player);
        else Broadcast($"<{player.Player.Username}> {message}");
    }

    public void Execute(string input, NetworkPlayer? player = null)
    {
        if (input.Length > ChatProtocol.MaxMessageBytes)
        {
            Reply(player, "Command is too long.");
            return;
        }
        string commandLine = input.Trim();
        int separator = commandLine.IndexOf(' ');
        string command = (separator < 0 ? commandLine : commandLine[..separator]).ToLowerInvariant();
        string argument = separator < 0 ? "" : commandLine[(separator + 1)..].Trim();
        if (player != null && (player.Player == null || !operators.Contains(player.Player.Username)))
        {
            Reply(player, "You do not have permission to use commands.");
            return;
        }

        try
        {
            switch (command)
            {
                case "/help" when argument.Length == 0:
                    Reply(player, player == null
                        ? "Commands: /help, /tps, /traffic, /time get|set, /weather get|set, /give <player> <item> [count], /summon sheep x y z, /tp <player> x y z, /op <username>, /quit"
                        : "Commands: /help, /tps, /traffic, /time get|set, /weather get|set, /give [player] <item> [count], /summon sheep [x y z], /tp <player> x y z");
                    break;
                case "/tps" when argument.Length == 0:
                    Reply(player, $"Server TPS: {Server.CurrentTps:F1}/{Server.Settings.TicksPerSecond} " +
                        $"(average accepted player updates/sec; {Server.DroppedPackets} requests rate-limited).");
                    break;
                case "/traffic" when argument.Length == 0:
                    var entries = new List<(string name, long received, long sent)>();
                    long totalReceived = 0, totalSent = 0;
                    foreach (var net in Server.Players.Keys)
                    {
                        var online = net.Player;
                        if (!net.Connected || online is null) continue;
                        (long received, long sent) = net.TrafficBytes;
                        entries.Add((online.Username, received, sent));
                        totalReceived += received;
                        totalSent += sent;
                    }
                    string total = $"Total: up {Server.FormatBytes(totalReceived)}, down {Server.FormatBytes(totalSent)} ({entries.Count} online).";
                    if (entries.Count == 0) { Reply(player, total); break; }
                    string details = string.Join(" | ", entries
                        .OrderBy(o => o.name, StringComparer.Ordinal)
                        .Select(o => $"{o.name}: up {Server.FormatBytes(o.received)}, down {Server.FormatBytes(o.sent)}"));
                    Reply(player, details + " | " + total);
                    break;
                case "/time":
                    HandleTime(argument, player);
                    break;
                case "/weather":
                    HandleWeather(argument, player);
                    break;
                case "/give":
                    HandleGive(argument, player);
                    break;
                case "/summon":
                    HandleSummon(argument, player);
                    break;
                case "/tp":
                    HandleTeleport(argument, player);
                    break;
                case "/op" when player != null:
                    Reply(player, "Only the server console can grant operator status.");
                    break;
                case "/op":
                    if (argument.Length == 0 || argument.Length > 128 || argument.Any(char.IsControl))
                        Reply(null, "Usage: /op <username>");
                    else
                    {
                        GrantOperator(argument);
                        Reply(null, $"{argument} is now an operator.");
                        foreach (var target in Server.Players.Keys.Where(target => target.Player?.Username == argument && target.Connected))
                            Reply(target, "You are now an operator.");
                    }
                    break;
                default:
                    Reply(player, "Unknown command. Use /help.");
                    break;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Data.Common.DbException)
        {
            Console.Error.WriteLine($"Command failed: {exception.Message}");
            Reply(player, "Command failed: could not save world data.");
        }
    }

    private void HandleSummon(string argument, NetworkPlayer? player)
    {
        string[] parts = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (entities == null) { Reply(player, "Entities are unavailable."); return; }
        if (parts.Length == 0 || !entities.TryGetKind(parts[0], out var kind))
        { Reply(player, $"Usage: /summon <{string.Join('|', entities.Names)}> [x y z]"); return; }
        Vector3 position;
        if (parts.Length == 1 && player?.Player != null && player.HasTransform)
            position = new(player.Transform.PositionX, player.Transform.PositionY, player.Transform.PositionZ);
        else if (!TryPosition(parts[1..], out position))
        { Reply(player, $"Usage: /summon {kind.Name} [x y z] (console requires coordinates)"); return; }
        if (!entities.Summon(kind, position, out string error)) { Reply(player, error); return; }
        Reply(player, $"Summoned {kind.Name}.");
    }

    private void HandleTeleport(string argument, NetworkPlayer? player)
    {
        string[] parts = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int coordinateCount = parts.Length > 0 && parts[^1].Contains(',') ? 1 : 3;
        if (parts.Length <= coordinateCount || !TryPosition(parts[^coordinateCount..], out var position))
        { Reply(player, "Usage: /tp <player> <x y z|x,y,z>"); return; }
        string username = string.Join(' ', parts[..^coordinateCount]);
        var target = Server.Players.Keys.FirstOrDefault(candidate => candidate.Connected &&
            candidate.Player?.Username == username && candidate.HasTransform);
        if (target == null) { Reply(player, "Player is not online."); return; }
        if (teleport == null) { Reply(player, "Teleport is unavailable."); return; }
        teleport(target, position);
        entities?.RefreshObserver(target);
        Reply(player, $"Teleported {username}.");
    }

    private static bool TryPosition(string[] parts, out Vector3 position)
    {
        position = default;
        if (parts.Length == 1) parts = parts[0].Split(',');
        if (parts.Length != 3 || !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
            !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y) ||
            !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) ||
            !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) return false;
        position = new Vector3(Math.Clamp(x, -EntityProtocol.WorldLimit, EntityProtocol.WorldLimit),
            Math.Clamp(y, -EntityProtocol.WorldLimit, EntityProtocol.WorldLimit),
            Math.Clamp(z, -EntityProtocol.WorldLimit, EntityProtocol.WorldLimit));
        return true;
    }

    private static void HandleGive(string argument, NetworkPlayer? player)
    {
        string[] parts = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int end = parts.Length;
        int count = 1;
        if (end > 1 && int.TryParse(parts[end - 1], NumberStyles.None, CultureInfo.InvariantCulture, out int parsed))
        {
            count = parsed;
            end--;
        }
        if (end == 0 || count < 1 || count > InventoryProtocol.MaxStack || (end == 1 && player?.Player == null))
        {
            Reply(player, "Usage: /give [player] <item-id> [count]");
            return;
        }
        string itemId = parts[end - 1];
        string username = end == 1 ? player!.Player!.Username : string.Join(' ', parts[..(end - 1)]);
        if (!InventoryProtocol.IsValidItem(new InventorySlot(itemId, count)) || !Server.Inventory.Give(username, new InventorySlot(itemId, count)))
        {
            Reply(player, "Could not give item: invalid item, unknown player, or inventory full.");
            return;
        }
        Reply(player, $"Gave {count} {itemId} to {username}.");
    }

    private static void HandleTime(string argument, NetworkPlayer? player)
    {
        string[] parts = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1 && parts[0].Equals("get", StringComparison.OrdinalIgnoreCase))
        {
            int current = (int)(Server.WorldTime.NormalizedTime * WorldClock.MinutesPerDay);
            Reply(player, $"Time: {current / 60:00}:{current % 60:00} ({current} minutes).");
            return;
        }

        if (parts.Length == 2 && parts[0].Equals("set", StringComparison.OrdinalIgnoreCase))
        {
            int minutes = parts[1].ToLowerInvariant() switch
            {
                "day" => 504,
                "noon" => 720,
                "night" => 1224,
                "midnight" => 0,
                _ => int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : -1
            };
            if (minutes >= 0 && minutes < WorldClock.MinutesPerDay)
            {
                Server.WorldTime.SetTime((double)minutes / WorldClock.MinutesPerDay);
                Broadcast($"Time set to {minutes / 60:00}:{minutes % 60:00} ({minutes} minutes).");
                return;
            }
        }
        Reply(player, "Usage: /time get | /time set <0-1439|day|noon|night|midnight>");
    }

    private static void HandleWeather(string argument, NetworkPlayer? player)
    {
        string[] parts = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1 && parts[0].Equals("get", StringComparison.OrdinalIgnoreCase))
        {
            Reply(player, $"Weather: {Server.Weather.Current}.");
            return;
        }
        if (parts.Length == 2 && parts[0].Equals("set", StringComparison.OrdinalIgnoreCase))
        {
            string type = parts[1].ToLowerInvariant();
            if (Server.Weather.Set(type))
            {
                Broadcast($"Weather set to {type}.");
                return;
            }
            Reply(player, $"Unknown weather type '{type}'. Available: {string.Join(", ", WorldWeather.RegisteredTypes)}.");
            return;
        }
        Reply(player, "Usage: /weather get | /weather set <type>");
    }

    public static void Broadcast(string message)
    {
        Console.WriteLine(message);
        foreach (var player in Server.Players.Keys.Where(player => player.Player != null && player.Connected))
            Send(player, message);
    }

    private static void Reply(NetworkPlayer? player, string message)
    {
        if (player == null) Console.WriteLine(message);
        else Send(player, message);
    }

    private static void Send(NetworkPlayer player, string message)
    {
        try { player.Stream.SendPacket(new(ChatProtocol.ServerMessage, Encoding.UTF8.GetBytes(message))); }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
    }
}