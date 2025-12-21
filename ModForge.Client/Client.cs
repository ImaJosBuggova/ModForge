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

    readonly TcpClient client = new ();
    public NetworkStream Stream { get; private set; }

    public void Connect()
    {
        client.Connect(ServerIP, ServerPort);
        Stream = client.GetStream();
        new Thread(listnerThread) { IsBackground = true }.Start();

        // Send register message
        Stream.SendPacket(new(0, Encoding.UTF8.GetBytes(username)));
    }

    public void Disconnect()
    {
        try { client?.Close(); } catch { }
    }

    void listnerThread()
    {
        try
        {
            while (Connected)
            {
                var packet = Stream.HandlePacket();
                if (packet is not KeyValuePair<byte, byte[]> p) break;
                OnServerMessage?.Invoke(p);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("Listener error: " + ex.Message);
        }
    }
}