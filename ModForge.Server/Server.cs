using System.Linq.Expressions;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Text;
using System.Text.Json;
using ModForge.Server.Model;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Server;

public class Server
{
    public readonly int Port;
    public readonly DirectoryInfo SaveDir;

    public event Action<NetworkPlayer, KeyValuePair<byte, byte[]>> OnClientMessage;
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
            if(msg.Key == 0)
            {
                var username = Encoding.UTF8.GetString(msg.Value);
                using var ctx = DbFactory.CreateDbContext();
                var player = ctx.Players.FirstOrDefault(x => x.Username == username);
                
                if(player == null)
                {
                    player = ctx.Players.Add(new Player() { Username = username }).Entity;
                    ctx.SaveChanges();
                }

                client.Player = player;

                foreach(var np in Players.Where(x => x.Connected))
                    np.Stream.SendPacket(new KeyValuePair<byte, byte[]> (0, Encoding.UTF8.GetBytes($"{player.Username} joined the game")));
            }
            else if (msg.Key == 1)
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
                    if (existing.Contains((cx, cy, cz))) continue;
                    
                    ctx.Chunks.Add(new ()
                    {
                        X = cx,
                        Y = cy,
                        Z = cz,
                        Blocks = worldGen.GetChunkBlocks(cx, cy, cz)
                    });
                }

                ctx.SaveChanges();

                var chunks = ctx.Chunks.Where(c =>
                    c.X >= center.X - chunkRange && c.X <= center.X + chunkRange &&
                    c.Y >= center.Y - chunkRange && c.Y <= center.Y + chunkRange &&
                    c.Z >= center.Z - chunkRange && c.Z <= center.Z + chunkRange)
                .Select(c => new
                {
                    c.X,
                    c.Y,
                    c.Z,
                    Blocks = c.Blocks.Select(b => new BlockData
                    {
                        X = b.X,
                        Y = b.Y,
                        Z = b.Z,
                        T = b.Type
                    }).ToList()
                })
                .ToList();

                client.Stream.SendPacket(new (1, ));
                // return surface blocks
                // Send("BLOCKDATA " + JsonSerializer.Serialize(ctx.Blocks
                //     .Where(b =>
                //         b.Chunk!.X >= center.X - chunkRange && b.Chunk.X <= center.X + chunkRange &&
                //         b.Chunk.Y >= center.Y - chunkRange && b.Chunk.Y <= center.Y + chunkRange &&
                //         b.Chunk.Z >= center.Z - chunkRange && b.Chunk.Z <= center.Z + chunkRange)
                //     .Select(b => new BlockData
                //     {
                //         X = b.X,
                //         Y = b.Y,
                //         Z = b.Z,
                //         T = b.Type
                //     })), [client]);
            }
        //         if(client.Player == null) return;

        //         using var ctx = DbFactory.CreateDbContext();

        //         var center = client.Player.GetChunkPosition(16);
        //         var chunkRange = 1;

        //         // build list of needed chunk positions
        //         var needed = new HashSet<(int X, int Y, int Z)>();

        //         for (int x = -chunkRange; x <= chunkRange; x++)
        //         for (int y = -chunkRange; y <= chunkRange; y++)
        //         for (int z = -chunkRange; z <= chunkRange; z++)
        //         needed.Add(((int)center.X + x, (int)center.Y + y, (int)center.Z + z));

        //         // load existing chunks in ONE query (range-filtered)
        //         var existing = ctx.Chunks
        //             .Where(c =>
        //                 c.X >= center.X - chunkRange && c.X <= center.X + chunkRange &&
        //                 c.Y >= center.Y - chunkRange && c.Y <= center.Y + chunkRange &&
        //                 c.Z >= center.Z - chunkRange && c.Z <= center.Z + chunkRange)
        //             .Select(c => new { c.X, c.Y, c.Z })
        //             .AsEnumerable()                 // switch to LINQ-to-Objects
        //             .Select(c => (c.X, c.Y, c.Z))
        //             .ToHashSet();

        //         // generate missing chunks
        //         foreach (var (cx, cy, cz) in needed)
        //         {
        //             if (!existing.Contains((cx, cy, cz)))
        //             {
        //                 var chunk = new Chunk
        //                 {
        //                     X = cx,
        //                     Y = cy,
        //                     Z = cz,
        //                     Blocks = worldGen.GetChunkBlocks(cx, cy, cz)
        //                 };

        //                 ctx.Chunks.Add(chunk);
        //             }
        //         }

        //         ctx.SaveChanges();

        //         // return surface blocks
        //         // Send("BLOCKDATA " + JsonSerializer.Serialize(ctx.Blocks
        //         //     .Where(b =>
        //         //         b.Chunk!.X >= center.X - chunkRange && b.Chunk.X <= center.X + chunkRange &&
        //         //         b.Chunk.Y >= center.Y - chunkRange && b.Chunk.Y <= center.Y + chunkRange &&
        //         //         b.Chunk.Z >= center.Z - chunkRange && b.Chunk.Z <= center.Z + chunkRange)
        //         //     .Select(b => new BlockData
        //         //     {
        //         //         X = b.X,
        //         //         Y = b.Y,
        //         //         Z = b.Z,
        //         //         T = b.Type
        //         //     })), [client]);
        //     }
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
            if(input.StartsWith("/"))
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

    void handleClient(NetworkPlayer player)
    {
        try
        {
            while (player.Connected)
            {
                var packet = player.Stream.HandlePacket();
                if (packet is not KeyValuePair<byte, byte[]> p) break;
                // byte[]? prefix = readExact(player.Stream, 4);
                // if (prefix == null) break;

                // byte[]? payload = readExact(player.Stream, BitConverter.ToInt32(prefix, 0));
                // if (payload == null) break;

                OnClientMessage?.Invoke(player, p);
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
}