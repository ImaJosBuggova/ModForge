using System.Net;
using System.Net.Sockets;
using System.Text;
using ModForge.Server.Model;
using ModForge.Core;
using ModForge.Core.Network;
using System.Reflection.Metadata.Ecma335;

namespace ModForge.Server;

public class Server
{
    public readonly int Port;
    public readonly DirectoryInfo SaveDir;
    public event Action<NetworkPlayer, KeyValuePair<byte, byte[]>> OnClientMessage;
    public DbFactory DbFactory;
    public readonly List<NetworkPlayer> Players = [];
    readonly TcpListener server;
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
            if(msg.Key == 0) // LOGIN MSG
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

                Console.WriteLine($"{player.Username} joined the game");
            }
            else if (msg.Key == 1) // GET CHUNK
            {
                if(client.Player == null) return;
                using var ctx = DbFactory.CreateDbContext();

                var center = client.Player.GetChunkPosition(16);
                var chunkRange = 1;
                
                var request = new ChunkRequestData();
                request.Deserialize(msg.Value);

                int realX = request.X - 128 + (int)center.X;
                int realY = request.Y - 128 + (int)center.Y;
                int realZ = request.Z - 128 + (int)center.Z;

                if(Math.Abs(realX) > chunkRange || Math.Abs(realY) > chunkRange || Math.Abs(realZ) > chunkRange) return;

                var chunk = ctx.Chunks.FirstOrDefault(x => x.X == realX && x.Y == realY && x.Z == realZ);
                if(chunk == null)
                {
                    chunk = ctx.Chunks.Add(new Chunk()
                    {
                        X = realX,
                        Y = realY,
                        Z = realZ,
                        Blocks = worldGen.GetChunkBlocks(realX, realY, realZ)
                    }).Entity;
                    ctx.SaveChanges();
                }

                

                var typeList = new List<string>();
                var blockData = new List<BlockData>();
                
                foreach(var block in chunk.Blocks.Where(x => x.Surface))
                {
                    int typeid = typeList.IndexOf(block.Type);
                    if(typeid == -1)
                    {
                        typeList.Add(block.Type);
                        typeid = typeList.Count - 1;
                    }

                    blockData.Add(new()
                    {
                        X = block.X,
                        Y = block.Y,
                        Z = block.Z,
                        T = (byte)typeid
                    });
                }

                if(blockData.Count == 0) return;
                //Console.WriteLine($"Sending chunk {chunk.X}, {chunk.Y}, {chunk.Z} with {blockData.Count} blocks to {client.Player.Username}");

                client.Stream.SendPacket(new (1, new ChunkData
                {
                    X = request.X,
                    Y = request.Y,
                    Z = request.Z,
                    Size = 16,
                    Blocks = [.. blockData],
                    TypeSet = [.. typeList]
                }.Serialize()));
            }
            else if(msg.Key == 2)
            {
                if(client.Player == null) return;
                using var ctx = DbFactory.CreateDbContext();

                var transform = new PlayerTransformData();
                transform.Deserialize(msg.Value);

                var player = ctx.Players.Find(client.Player.Id);
                if(player == null) return;
                player.PositionX = transform.PositionX;
                player.PositionY = transform.PositionY;
                player.PositionZ = transform.PositionZ;
                player.RotationX = transform.RotationX;
                player.RotationY = transform.RotationY;
                ctx.SaveChanges();

                client.Player = player;

                Console.WriteLine($"{player.Username} > P: {player.PositionX:N2} {player.PositionY:N2} {player.PositionZ:N2} R: {player.RotationX:N2} {player.RotationY:N2}");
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
        while (player.Connected)
        {
            var packet = player.Stream.HandlePacket();
            if (packet is not KeyValuePair<byte, byte[]> p) break;
            OnClientMessage?.Invoke(player, p);
        }
        
        Console.WriteLine("Client disconnected");
        Players.Remove(player);
        try { player.Client.Close(); } catch { }
    }
}