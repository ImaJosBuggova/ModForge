using System.Linq.Expressions;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Text;
using System.Text.Json;
using ModForge.Server.Model;

namespace ModForge.Server;

public class Server
{
    public readonly int Port;
    public readonly DirectoryInfo SaveDir;

    public event Action<NetworkPlayer, string> OnClientMessage;
    //public readonly Dictionary<string, Action<Server, TcpClient, string>> ClientCommands = [];

    public DbFactory DbFactory;

    //public readonly Dictionary<TcpClient, Player?> Players = [];
    public readonly List<NetworkPlayer> Players = [];

    readonly TcpListener server;

    //readonly List<TcpClient> clients = [];

    readonly WorldGen worldGen;

    public Server(int port, DirectoryInfo saveDir)
    {
        Port = port;
        SaveDir = saveDir;

        DbFactory = new (Path.Combine(saveDir.FullName, "data.db"));

        server = new (IPAddress.Any, port);

        var worldGenTypeStr = Path.GetFileNameWithoutExtension(saveDir.GetFiles("*.worldgen").FirstOrDefault()?.Name);
        worldGen = (WorldGen)Activator.CreateInstance(Type.GetType(worldGenTypeStr!)!)!;

        OnClientMessage += (client, msg) =>
        {
            if(msg.StartsWith("LOGIN "))
            {
                var username = msg.Split(" ")[1];

                if(string.IsNullOrEmpty(username)) return;

                using var ctx = DbFactory.CreateDbContext();

                var player = ctx.Players.FirstOrDefault(x => x.Username == username);
                if(player == null)
                {
                    player = ctx.Players.Add(new Player()
                    {
                        Username = username
                    }).Entity;

                    ctx.SaveChanges();
                }
                client.Player = player;

                Send($"SVRMSG {player.Username} joined the game");
            }
            else if (msg == "GETBLOCKS")
            {
                if(!client.LoggedIn) return;

                // dohvati blockove oko playera
                var chunkPos = client.Player!.GetChunkPosition(16);
                var chunkRange = 1;
                List<BlockData> blocks = [];
                //Dictionary<Vector3, string> blocks = [];

                for(int x = -chunkRange; x <= chunkRange; x++)
                {
                    for(int y = -chunkRange; y <= chunkRange; y++)
                    {
                        for(int z = -chunkRange; z <= chunkRange; z++)
                        {
                            blocks.AddRange(worldGen.GetChunkSurfaceBlocks(x, y, z));
                        }
                    }
                }

                Send("BLOCKDATA " + JsonSerializer.Serialize(blocks), [client]);
            }
        };
    }

    public void Start()
    {
        server.Start();
        new Thread(acceptClients).Start();

        Console.WriteLine("Server started");

        // Server console loop
        while (true)
        {
            string input = Console.ReadLine() ?? "";
            if (input == "/quit") break;
            Send($"SVRMSG {input}");
        }

        Stop();
    }

    public void Stop()
    {
        server.Stop();

        foreach (var player in Players) player.Client.Close();
        Players.Clear();
    }

    void acceptClients()
    {
        while (true)
        {
            try
            {
                var netPlayer = new NetworkPlayer(server.AcceptTcpClient());
                //var client = server.AcceptTcpClient();
                Players.Add(netPlayer);
                //Players.Add(client, null);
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

    void handleClient(NetworkPlayer player)
    {
        try
        {
            //var stream = client.Client.GetStream();

            while (player.Connected)
            {
                byte[]? prefix = readExact(player.Stream, 4);
                if (prefix == null) break;

                int length = BitConverter.ToInt32(prefix, 0);

                Console.WriteLine($"data-length: {length} b");

                byte[]? payload = readExact(player.Stream, length);
                if (payload == null) break;

                string msg = Encoding.UTF8.GetString(payload);

                Console.WriteLine($"data: {msg}");

                OnClientMessage?.Invoke(player, msg);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Client error: {ex.Message}");
        }
        finally
        {
            Console.WriteLine("Client disconnected");
            Players.Remove(player);
            try { player.Client.Close(); } catch { }
        }
    }
    
    public void Send(string msg, NetworkPlayer[]? players = null)
    {
        var payload = Encoding.UTF8.GetBytes(msg);
        var header = BitConverter.GetBytes(payload.Length);

        Console.WriteLine($"Sending data: {payload.Length} b");

        foreach (var stream in players?.Select(x => x.Stream) ?? Players.Select(x => x.Stream))
        {
            try
            {
                stream.Write(header, 0, 4);
                stream.Write(payload, 0, payload.Length);
            }
            catch
            {
                try { stream.Close(); } catch { }
            }
        }
    }

    byte[]? readExact(NetworkStream stream, int count)
    {
        byte[] buffer = new byte[count];
        int offset = 0;

        while (offset < count)
        {
            int read;
            try
            {
                read = stream.Read(buffer, offset, count - offset);
            }
            catch
            {
                return null;
            }

            if (read <= 0)
                return null;

            offset += read;
        }

        return buffer;
    }
}