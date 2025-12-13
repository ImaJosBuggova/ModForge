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
                if(client.Player == null) return;

                using var ctx = DbFactory.CreateDbContext();

                var center = client.Player.GetChunkPosition(16);
                var chunkRange = 1;

                // build list of needed chunk positions
                var needed = new HashSet<(int X, int Y, int Z)>();

                for (int x = -chunkRange; x <= chunkRange; x++)
                for (int y = -chunkRange; y <= chunkRange; y++)
                for (int z = -chunkRange; z <= chunkRange; z++)
                needed.Add(((int)center.X + x, (int)center.Y + y, (int)center.Z + z));

                // load existing chunks in ONE query (range-filtered)
                var existing = ctx.Chunks
                    .Where(c =>
                        c.X >= center.X - chunkRange && c.X <= center.X + chunkRange &&
                        c.Y >= center.Y - chunkRange && c.Y <= center.Y + chunkRange &&
                        c.Z >= center.Z - chunkRange && c.Z <= center.Z + chunkRange)
                    .Select(c => new { c.X, c.Y, c.Z })
                    .AsEnumerable()                 // switch to LINQ-to-Objects
                    .Select(c => (c.X, c.Y, c.Z))
                    .ToHashSet();

                // generate missing chunks
                foreach (var (cx, cy, cz) in needed)
                {
                    if (!existing.Contains((cx, cy, cz)))
                    {
                        var chunk = new Chunk
                        {
                            X = cx,
                            Y = cy,
                            Z = cz,
                            Blocks = worldGen.GetChunkBlocks(cx, cy, cz)
                        };

                        ctx.Chunks.Add(chunk);
                    }
                }

                ctx.SaveChanges();

                // gen chunks if non existant
                // for (int x = -chunkRange; x <= chunkRange; x++)
                // for (int y = -chunkRange; y <= chunkRange; y++)
                // for (int z = -chunkRange; z <= chunkRange; z++)
                // {
                //     int cx = (int)center.X + x;
                //     int cy = (int)center.Y + y;
                //     int cz = (int)center.Z + z;

                //     if (!ctx.Chunks.Any(c => c.X == cx && c.Y == cy && c.Z == cz))
                //     {
                //         var chunk = new Chunk
                //         {
                //             X = cx,
                //             Y = cy,
                //             Z = cz,
                //             Blocks = worldGen.GetChunkBlocks(cx, cy, cz)
                //         };

                //         ctx.Chunks.Add(chunk);
                //     }
                // }

                // ctx.SaveChanges();
                // for(int x = -chunkRange; x <= chunkRange; x++)
                // {
                //     for(int y = -chunkRange; y <= chunkRange; y++)
                //     {
                //         for(int z = -chunkRange; z <= chunkRange; z++)
                //         {
                //             if(!ctx.Chunks.Any(c => c.X == x && c.Y == y && c.Z == z))
                //             {
                //                 var chunk = new Chunk()
                //                 {
                //                     X = x,
                //                     Y = y,
                //                     Z = z,
                //                     Blocks = worldGen.GetChunkBlocks(x, y, z)
                //                 };

                //                 //chunk.SetSurfaceBlocks();

                //                 ctx.Chunks.Add(chunk);
                //                 ctx.SaveChanges();
                //             }
                                
                //         }
                //     }
                // }

                // return surface blocks
                Send("BLOCKDATA " + JsonSerializer.Serialize(ctx.Blocks
                    .Where(b =>
                        b.Chunk!.X >= center.X - chunkRange && b.Chunk.X <= center.X + chunkRange &&
                        b.Chunk.Y >= center.Y - chunkRange && b.Chunk.Y <= center.Y + chunkRange &&
                        b.Chunk.Z >= center.Z - chunkRange && b.Chunk.Z <= center.Z + chunkRange)
                    .Select(b => new BlockData
                    {
                        X = b.X,
                        Y = b.Y,
                        Z = b.Z,
                        T = b.Type
                    })), [client]);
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
            while (player.Connected)
            {
                byte[]? prefix = readExact(player.Stream, 4);
                if (prefix == null) break;

                byte[]? payload = readExact(player.Stream, BitConverter.ToInt32(prefix, 0));
                if (payload == null) break;

                OnClientMessage?.Invoke(player, Encoding.UTF8.GetString(payload));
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

        foreach (var stream in players?.Select(x => x.Stream) ?? Players.Select(x => x.Stream))
        {
            try
            {
                stream.Write(BitConverter.GetBytes(payload.Length), 0, 4);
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