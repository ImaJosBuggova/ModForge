using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using Microsoft.EntityFrameworkCore.Infrastructure;
using ModForge.Server.Model;

namespace ModForge.Server;

public class Server
{
    public readonly int Port;
    public readonly DirectoryInfo SaveDir;

    public readonly Dictionary<string, Func<Server, string, string>> ClientCommands = [];

    public DbFactory DbFactory;

    readonly TcpListener server;
    readonly List<TcpClient> clients = [];

    public Server(int port, DirectoryInfo saveDir)
    {
        Port = port;
        SaveDir = saveDir;

        DbFactory = new (Path.Combine(saveDir.FullName, "data.db"));
        server = new (IPAddress.Any, port);

        ClientCommands.Add("register", (svr, username) =>
        {
            if(string.IsNullOrEmpty(username)) return "fail";

            using var ctx = svr.DbFactory.CreateDbContext();
            
            var player = ctx.Players.FirstOrDefault(x => x.Username == username);
            if(player == null)
            {
                player = ctx.Players.Add(new Player()
                {
                    Username = username,
                    Position = new System.Numerics.Vector3() // TODO: ovdje treba uhvatit iz world gen-a spawnpoint
                }).Entity;
                ctx.SaveChanges();
            }
        });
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
            broadcast("[SERVER] " + input);
        }

        Stop();
    }

    public void Stop()
    {
        server.Stop();

        foreach (var c in clients) c.Close();
        clients.Clear();
    }

    void acceptClients()
    {
        while (true)
        {
            try
            {
                var client = server.AcceptTcpClient();
                clients.Add(client);
                new Thread(() => handleClient(client)) { IsBackground = true }.Start();
            }
            catch (SocketException)
            {
                // listener stopped -> exit accept loop
                break;
            }

            Console.WriteLine("Client connected");
            
        }
    }

    void handleClient(TcpClient client)
    {
        NetworkStream stream = client.GetStream();
        byte[] buffer = new byte[1024];
        try
        {
            while (true)
            {
                int bytes = stream.Read(buffer, 0, buffer.Length);

                if (bytes == 0) break;

                var message = Encoding.UTF8.GetString(buffer, 0, bytes);
                var handled = false;

                foreach(var cmd in ClientCommands)
                {
                    if(message.StartsWith(cmd.Key + " "))
                    {
                        var data = Encoding.UTF8.GetBytes(cmd.Value(this, message[(cmd.Key.Length + 1)..]));
                        stream.Write(data, 0, data.Length);
                        handled = true;
                        break;
                    }
                }

                if(!handled)
                {
                    byte[] data = Encoding.UTF8.GetBytes("unknown command");
                    stream.Write(data, 0, data.Length);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Client error: {ex.Message}");
        }
        finally
        {
            Console.WriteLine("Client disconnected");
            clients.Remove(client);
            try { client.Close(); } catch { }
        }
    }
    
    void broadcast(string msg)
    {
        byte[] data = Encoding.UTF8.GetBytes(msg);
    
        foreach (var c in clients)
        {
            try
            {
                c.GetStream().Write(data, 0, data.Length);
            }
            catch
            {
                try { c.Close(); } catch { }
            }
        }
    }
}