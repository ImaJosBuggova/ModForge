using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Client;

public static class Client
{
    //public static event Action<KeyValuePair<byte, byte[]>> OnServerMessage;
    public static event EventHandler<NetworkPacket> PacketReceived;
    public static NetworkStream Stream { get; private set; }
    
    static readonly TcpClient client = new ();

    public static void Connect(string ip, short port, string username)
    {
        client.Connect(ip, port);
        Stream = client.GetStream();
        new Thread(listnerThread) { IsBackground = true }.Start();

        // Send register message
        Stream.SendPacket(new(0, Encoding.UTF8.GetBytes(username)));
    }

    public static void Disconnect()
    {
        try { client?.Close(); } catch { }
    }

    static void listnerThread()
    {
        try
        {
            while (client.Connected)
            {
                var packet = Stream.HandlePacket();
                if (packet is not NetworkPacket p) break;
                PacketReceived?.Invoke(null, p);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("Listener error: " + ex.Message);
        }
    }
}