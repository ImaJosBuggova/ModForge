using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Client;

public static class Client
{
    //public static event Action<KeyValuePair<byte, byte[]>> OnServerMessage;
    static readonly ConcurrentQueue<NetworkPacket> packets = new();
    public static NetworkStream Stream { get; private set; }
    
    static readonly object sync = new();
    static TcpClient client;
    public static bool IsConnected { get { lock (sync) return client != null; } }
    public static event Action Disconnected;

    public static void Connect(string ip, short port, string username) => Connect(ip, (int)port, username);

    public static void Connect(string ip, int port, string username)
    {
        Disconnect();
        var connection = new TcpClient { NoDelay = true };
        try
        {
            connection.Connect(ip, port);
            var stream = connection.GetStream();
            stream.SendPacket(new(0, Encoding.UTF8.GetBytes(username)));
            lock (sync)
            {
                while (packets.TryDequeue(out _)) { }
                client = connection;
                Stream = stream;
            }
            new Thread(() => listnerThread(connection, stream)) { IsBackground = true }.Start();
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public static void Disconnect()
    {
        TcpClient connection;
        lock (sync)
        {
            connection = client;
            client = null;
            Stream = null;
            while (packets.TryDequeue(out _)) { }
        }
        if (connection == null) return;
        connection.Close();
        Disconnected?.Invoke();
    }

    public static bool TryReceive(out NetworkPacket packet) => packets.TryDequeue(out packet);

    public static bool TrySend(NetworkPacket packet)
    {
        NetworkStream stream;
        lock (sync) stream = Stream;
        if (stream == null) return false;
        try { stream.SendPacket(packet); return true; }
        catch (IOException) { return false; }
        catch (ObjectDisposedException) { return false; }
    }

    static void listnerThread(TcpClient connection, NetworkStream stream)
    {
        try
        {
            while (connection.Connected)
            {
                var packet = stream.HandlePacket();
                if (packet is not NetworkPacket p)
                {
                    Console.WriteLine("Disconnected from server.");
                    break;
                }
                lock (sync)
                {
                    if (client != connection) break;
                    packets.Enqueue(p);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("Listener error: " + ex.Message);
        }
        finally
        {
            bool disconnected = false;
            lock (sync)
            {
                if (client == connection)
                {
                    client = null;
                    Stream = null;
                    disconnected = true;
                }
            }
            connection.Close();
            if (disconnected) Disconnected?.Invoke();
        }
    }
}