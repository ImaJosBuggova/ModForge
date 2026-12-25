using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Server;

public class ServerSettings : AppData
{
    public int Port { get; set; } = 7777;
    public int TicksPerSecond { get; set; } = 20;
}

public static class Server
{
    public static readonly ServerSettings Settings = AppData.Load<ServerSettings>("settings.json");
    public static event EventHandler<NetworkPacket>? PacketReceived;
    public static event Action<NetworkPlayer>? PlayerDisconnected;
    public static readonly ConcurrentDictionary<NetworkPlayer, byte> Players = new();
    public static readonly object SyncRoot = new();
    public static WorldClock WorldTime { get; private set; } = null!;
    public static WorldWeather Weather { get; private set; } = null!;
    public static ServerCommands Commands { get; private set; } = null!;
    public static InventoryService Inventory { get; set; } = null!;
    public static IPAddress BindAddress { get; set; } = IPAddress.Any;
    public static double CurrentTps => Volatile.Read(ref currentTps);
    public static long DroppedPackets => Interlocked.Read(ref droppedPackets);

    /// <summary>Lifetime traffic of all current connections: bytes received (client upload) and sent (client download).</summary>
    public static (long received, long sent) TrafficBytes
    {
        get
        {
            long received = 0, sent = 0;
            foreach (var player in Players.Keys)
            {
                (long r, long s) = player.TrafficBytes;
                received += r;
                sent += s;
            }
            return (received, sent);
        }
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit + 1 < units.Length)
        {
            value /= 1024;
            unit++;
        }
        string number = unit == 0
            ? value.ToString("0", CultureInfo.InvariantCulture)
            : value.ToString("0.##", CultureInfo.InvariantCulture);
        return $"{number} {units[unit]}";
    }

    static TcpListener server = new (IPAddress.Any, Settings.Port);
    private static Timer? tpsTimer;
    private static long movementUpdates;
    private static long droppedPackets;
    private static double currentTps;
    private static long lastTpsSample = Stopwatch.GetTimestamp();

    public static void ConfigureWorld(DirectoryInfo saveDirectory)
    {
        WorldTime = new WorldClock(saveDirectory);
        Weather = new WorldWeather(saveDirectory);
        Commands = new ServerCommands(saveDirectory);
    }

    public static void Start()
    {
        if (Settings.TicksPerSecond is < ServerTickProtocol.MinTicksPerSecond or > ServerTickProtocol.MaxTicksPerSecond)
            throw new InvalidOperationException($"TicksPerSecond in settings.json must be between " +
                $"{ServerTickProtocol.MinTicksPerSecond} and {ServerTickProtocol.MaxTicksPerSecond}.");
        server = new (BindAddress, Settings.Port);

        server.Start();
        WorldTime.Start();
        lastTpsSample = Stopwatch.GetTimestamp();
        tpsTimer = new Timer(UpdateTps, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        new Thread(acceptClients).Start();

        Console.WriteLine($"Server started (tick limit: {Settings.TicksPerSecond} TPS)");

        // Server console loop
        while (true)
        {
            string? input = Console.ReadLine();
            if (input == null) break;
            lock (SyncRoot)
            {
                if (input.Trim().Equals("/quit", StringComparison.OrdinalIgnoreCase)) break;
                if (input.StartsWith('/')) Commands.Execute(input);
                else if (!string.IsNullOrWhiteSpace(input)) ServerCommands.Broadcast($"[Server] {input.Trim()}");
            }
        }

        Stop();
    }

    public static void Stop()
    {
        server.Stop();
        tpsTimer?.Dispose();
        tpsTimer = null;

        lock (SyncRoot)
        {
            WorldTime.Stop();
            foreach (var player in Players.Keys) player.Client.Close();
            Players.Clear();
        }
        (long received, long sent) = TrafficBytes;
        Console.WriteLine($"Total traffic: up {FormatBytes(received)}, down {FormatBytes(sent)}");
    }

    public static void RecordMovementTick() => Interlocked.Increment(ref movementUpdates);

    private static void UpdateTps(object? state)
    {
        long now = Stopwatch.GetTimestamp();
        double elapsed = (now - lastTpsSample) / (double)Stopwatch.Frequency;
        lastTpsSample = now;
        long updates = Interlocked.Exchange(ref movementUpdates, 0);
        int onlinePlayers = Players.Keys.Count(player => player.Player != null && player.Connected);
        Volatile.Write(ref currentTps, onlinePlayers == 0 ? 0 : updates / elapsed / onlinePlayers);
    }

    static void acceptClients()
    {
        while (true)
        {
            try
            {
                var netPlayer = new NetworkPlayer(server.AcceptTcpClient());
                Players.TryAdd(netPlayer, 0);
                new Thread(() => handleClient(netPlayer)) { IsBackground = true }.Start();
            }
            catch (SocketException)
            {
                // listener stopped -> exit accept loop
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (InvalidOperationException)
            {
                break;
            }

            Console.WriteLine("Client connected");
            
        }
    }

    static void handleClient(NetworkPlayer player)
    {
        try
        {
            player.StartWriter();
            while (player.Connected)
            {
                var packet = player.Stream.HandlePacket();
                if (packet is not NetworkPacket p) break;
                if (player.Player != null && !player.TryAcceptPacket(p.Code, Settings.TicksPerSecond))
                {
                    Interlocked.Increment(ref droppedPackets);
                    continue;
                }
                if (p.Code is 1 or ChunkBatchProtocol.RequestCode or ChunkBatchProtocol.AreaCode or
                    BlockInteractionProtocol.RequestCode or BlockInteractionProtocol.PredictedRequestCode or BlockInteractionProtocol.UnloadCode)
                    PacketReceived?.Invoke(player, p);
                else
                    lock (SyncRoot) PacketReceived?.Invoke(player, p);
            }
        }
        catch (IOException ex)
        {
            Console.WriteLine($"Client connection error: {ex.Message}");
        }
        finally
        {
            (long up, long down) = player.TrafficBytes;
            Console.WriteLine($"Client disconnected (traffic: up {FormatBytes(up)}, down {FormatBytes(down)})");
            try
            {
                lock (SyncRoot)
                {
                    Players.TryRemove(player, out _);
                    PlayerDisconnected?.Invoke(player);
                    if (player.Player != null)
                        ServerCommands.Broadcast($"{player.Player.Username} left the game");
                }
            }
            finally
            {
                player.DbContext?.Dispose();
                player.DbContext = null;
                player.Client.Close();
                player.StopWriter();
            }
        }
    }
}