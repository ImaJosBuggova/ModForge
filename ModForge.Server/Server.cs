using System.Net;
using System.Net.Sockets;
using System.Text;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Server;

public class ServerSettings : AppData
{
    public int Port { get; set; }
}



public static class Server
{
    public static readonly ServerSettings Settings = AppData.Load<ServerSettings>("settings.json");
    public static event EventHandler<NetworkPacket>? PacketReceived;
    public static readonly List<NetworkPlayer> Players = [];

    static TcpListener server = new (IPAddress.Any, Settings.Port);

    public static void Start()
    {
        server = new (IPAddress.Any, Settings.Port);

        server.Start();
        new Thread(acceptClients).Start();

        Console.WriteLine("Server started");

        // Server console loop
        while (true)
        {
            string input = Console.ReadLine() ?? "";
            if(input.StartsWith('/'))
            {
                if (input == "/quit") break;
            }
            else if (!string.IsNullOrEmpty(input))
            {
                foreach(var np in Players.Where(x => x.Connected))
                    np.Stream.SendPacket(new (0, Encoding.UTF8.GetBytes(input)));
            }
        }

        Stop();
    }

    public static void Stop()
    {
        server.Stop();

        foreach (var player in Players) player.Client.Close();
        Players.Clear();
    }

    static void acceptClients()
    {
        while (true)
        {
            try
            {
                var netPlayer = new NetworkPlayer(server.AcceptTcpClient());
                Players.Add(netPlayer);
                new Thread(() => handleClient(netPlayer)) { IsBackground = true }.Start();
            }
            catch (SocketException)
            {
                // listener stopped -> exit accept loop
                break;
            }

            Console.WriteLine("Client connected");
            
        }
    }

    static void handleClient(NetworkPlayer player)
    {
        while (player.Connected)
        {
            var packet = player.Stream.HandlePacket();
            if (packet is not NetworkPacket p) break;
            PacketReceived?.Invoke(player, p);
        }
        
        Console.WriteLine("Client disconnected");
        Players.Remove(player);
        try { player.Client.Close(); } catch { }
    }
}