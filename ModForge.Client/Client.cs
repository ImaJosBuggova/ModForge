using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;

namespace ModForge.Client;

public class Client(string serverIP, IConvertible serverPort, string username)
{
    public readonly string ServerIP = serverIP;
    public readonly short ServerPort = Convert.ToInt16(serverPort);
    public readonly string Username = username ?? "";

    public readonly Dictionary<string, Action<Client, string>> ServerCommands = [];

    readonly TcpClient client = new ();
    NetworkStream stream;

    public void Start()
    {
        client.Connect(ServerIP, ServerPort);
        stream = client.GetStream();
        // Start listener thread
        var thread = new Thread(listnerThread)
        {
            IsBackground = true
        };

        thread.Start();

        // Send register message
        SendMessage("register", Username);
        //using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
        //writer.WriteLine($"register {username}");
    }

    public void SendMessage(string cmd, string msg)
    {
        try
        {
            var data = Encoding.UTF8.GetBytes($"{cmd} {msg}");
            stream.Write(data, 0, data.Length);

            //using var writer = new StreamWriter(stream) { AutoFlush = true };
            //writer.WriteLine($"{cmd} {msg}");
        }
        catch (Exception ex)
        {
            Console.WriteLine("Writer error: " + ex.Message);
        }
    }

    void listnerThread()
    {
        try
        {
            NetworkStream stream = client.GetStream();
            byte[] buffer = new byte[1024];

            while (client.Connected)
            {
                int bytes = stream.Read(buffer, 0, buffer.Length);

                if (bytes == 0) break;

                var msg = Encoding.UTF8.GetString(buffer, 0, bytes);

                foreach(var cmd in ServerCommands.Where(x => msg.StartsWith(x + " ")))
                {
                    cmd.Value(this, msg[(cmd.Key.Length + 1)..]);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("Listener error: " + ex.Message);
        }
    }
}