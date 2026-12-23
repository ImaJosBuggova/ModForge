using System;
using System.IO;
using System.Net.Sockets;
using ModForge.Core.Network;

namespace ModForge.Client;

/// <summary>
/// Static facade over a single <see cref="ClientConnection"/> instance, keeping the
/// classic <c>Client.Connect / TrySend / TryReceive</c> API. Code that needs
/// concurrent connections (bots, probes) should use <see cref="ClientConnection"/> directly.
/// </summary>
public static class Client
{
    public static ClientConnection Connection { get; private set; }

    // Kept as a real private static field: tests obtain this socket via reflection.
    static TcpClient client;

    public static NetworkStream Stream => Connection?.Stream;

    public static bool IsConnected => Connection is { IsConnected: true };

    public static (long received, long sent) TrafficBytes => Connection?.TrafficBytes ?? (0L, 0L);

    public static event Action Disconnected;

    public static void Connect(string ip, short port, string username) => Connect(ip, (int)port, username);

    public static void Connect(string ip, int port, string username)
    {
        Disconnect();
        var connection = ClientConnection.Connect(ip, port, username);
        connection.Disconnected += OnConnectionDisconnected;
        Connection = connection;
        client = connection.Socket;
    }

    public static void Disconnect()
    {
        ClientConnection connection = Connection;
        Connection = null;
        client = null;
        connection?.Disconnect();
    }

    public static bool TryReceive(out NetworkPacket packet)
    {
        if (Connection is not { } connection)
        {
            packet = default;
            return false;
        }
        return connection.TryReceive(out packet);
    }

    public static bool TrySend(NetworkPacket packet)
    {
        if (Connection is not { } connection)
            return false;
        return connection.TrySend(packet);
    }

    static void OnConnectionDisconnected() => Disconnected?.Invoke();
}