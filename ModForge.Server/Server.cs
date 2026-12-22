using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Collections.Concurrent;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Server;

public class ServerSettings : AppData
{
    public int Port { get; set; } = 7777;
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

    static TcpListener server = new (IPAddress.Any, Settings.Port);

    public static void ConfigureWorld(DirectoryInfo saveDirectory)
    {
        WorldTime = new WorldClock(saveDirectory);
        Weather = new WorldWeather(saveDirectory);
        Commands = new ServerCommands(saveDirectory);
    }

    public static void Start()
    {
        server = new (BindAddress, Settings.Port);

        server.Start();
        WorldTime.Start();
        new Thread(acceptClients).Start();

        Console.WriteLine("Server started");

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

        lock (SyncRoot)
        {
            WorldTime.Stop();
            foreach (var player in Players.Keys) player.Client.Close();
            Players.Clear();
        }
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
            while (player.Connected)
            {
                var packet = player.Stream.HandlePacket();
                if (packet is not NetworkPacket p) break;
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
            Console.WriteLine("Client disconnected");
            lock (SyncRoot)
            {
                Players.TryRemove(player, out _);
                PlayerDisconnected?.Invoke(player);
                if (player.Player != null)
                    ServerCommands.Broadcast($"{player.Player.Username} left the game");
            }
            player.Client.Close();
        }
    }
}