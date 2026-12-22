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
    private sealed class Traffic
    {
        public long Received;
        public long Sent;
    }
    private static Traffic traffic = new();
    public static bool IsConnected { get { lock (sync) return client != null; } }
    public static event Action Disconnected;
    public static (long received, long sent) TrafficBytes
    {
        get
        {
            lock (sync) return (Interlocked.Read(ref traffic.Received), Interlocked.Read(ref traffic.Sent));
        }
    }

    public static void Connect(string ip, short port, string username) => Connect(ip, (int)port, username);

    public static void Connect(string ip, int port, string username)
    {
        Disconnect();
        var connection = new TcpClient { NoDelay = true };
        try
        {
            connection.Connect(ip, port);
            var stream = connection.GetStream();
            var counters = new Traffic();
            var login = new NetworkPacket(0, Encoding.UTF8.GetBytes(username));
            stream.SendPacket(login);
            Interlocked.Add(ref counters.Sent, 3 + login.Data.Length);
            lock (sync)
            {
                while (packets.TryDequeue(out _)) { }
                client = connection;
                Stream = stream;
                traffic = counters;
            }
            new Thread(() => listnerThread(connection, stream, counters)) { IsBackground = true }.Start();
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
        Traffic counters;
        lock (sync) { stream = Stream; counters = traffic; }
        if (stream == null) return false;
        try
        {
            stream.SendPacket(packet);
            Interlocked.Add(ref counters.Sent, 3 + packet.Data.Length);
            return true;
        }
        catch (IOException) { return false; }
        catch (ObjectDisposedException) { return false; }
    }

    static void listnerThread(TcpClient connection, NetworkStream stream, Traffic counters)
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
                Interlocked.Add(ref counters.Received, 3 + p.Data.Length);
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