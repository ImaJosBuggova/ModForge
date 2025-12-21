using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using ModForge.Core;

namespace ModForge.Client;

public class Client(string serverIP, IConvertible serverPort, string username)
{
    public event Action<KeyValuePair<byte, byte[]>> OnServerMessage; 

    public readonly string ServerIP = serverIP;
    public readonly short ServerPort = Convert.ToInt16(serverPort);
    public readonly string Username = username ?? "";

    public bool Connected => client.Connected;

    //public readonly Dictionary<string, Action<Client, string>> ServerCommands = [];

    readonly TcpClient client = new ();
    public NetworkStream Stream { get; private set; }

    public void Connect()
    {
        client.Connect(ServerIP, ServerPort);
        Stream = client.GetStream();
        new Thread(listnerThread) { IsBackground = true }.Start();

        // Send register message
        Stream.SendPacket(new(0, Encoding.UTF8.GetBytes(username)));
        //Send($"LOGIN {username}");
        //using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
        //writer.WriteLine($"register {username}");
    }

    public void Disconnect()
    {
        try { client?.Close(); } catch { }
    }

    // public void Send(string message)
    // {
    //     if (!Connected) return;

    //     byte[] payload = Encoding.UTF8.GetBytes(message);

    //     try
    //     {
    //         stream.Write(BitConverter.GetBytes(payload.Length), 0, 4);
    //         stream.Write(payload, 0, payload.Length);
    //     }
    //     catch
    //     {
    //         Disconnect();
    //     }
    // }

    void listnerThread()
    {
        try
        {
            while (Connected)
            {
                var packet = Stream.HandlePacket();
                if (packet is not KeyValuePair<byte, byte[]> p) break;
                OnServerMessage?.Invoke(p);
                // byte[] lengthBytes = readExact(4);
                // if (lengthBytes == null) break;
                // int length = BitConverter.ToInt32(lengthBytes);

                // Console.WriteLine(length);

                // // Read payload
                // byte[] data = readExact(length);
                // if (data == null) break;

                // string msg = Encoding.UTF8.GetString(data);

                // Console.WriteLine(msg);

                // OnServerMessage?.Invoke(msg);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("Listener error: " + ex.Message);
        }
    }
}