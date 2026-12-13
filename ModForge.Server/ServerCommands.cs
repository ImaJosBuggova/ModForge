using System.Globalization;
using System.Text;
using System.Text.Json;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Server;

public sealed class ServerCommands
{
    private readonly string operatorsPath;
    private readonly HashSet<string> operators;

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
                        ? "Commands: /help, /time get|set, /weather get|set, /give <player> <item> [count], /op <username>, /quit"
                        : "Commands: /help, /time get|set, /weather get|set, /give [player] <item> [count]");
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
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Command failed: {exception.Message}");
            Reply(player, "Command failed: could not save world data.");
        }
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