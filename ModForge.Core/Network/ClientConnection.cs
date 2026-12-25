using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Text;

#nullable disable

namespace ModForge.Core.Network;

/// <summary>
/// Instance-based TCP client transport. Each instance owns a single connection,
/// its own receive queue, traffic counters and a background listener thread.
/// The static <c>Client</c> facade delegates to a single instance, while bots and
/// probes can create independent concurrent connections without MonoGame.
/// </summary>
public sealed class ClientConnection : IDisposable
{
    // Large enough to absorb the login burst (weather + inventory + recipe catalog + entities +
    // item drops + first chunk batch + all visible player states) without the listener stalling
    // and creating backpressure against the server.
    private const int MaxQueuedPackets = 2048;
    private readonly object sync = new();
    private readonly ConcurrentQueue<NetworkPacket> packets = new();
    private readonly SemaphoreSlim packetSlots = new(MaxQueuedPackets, MaxQueuedPackets);
    private readonly TcpClient socket;
    private readonly NetworkStream stream;
    private long receivedBytes;
    private long sentBytes;
    private bool connected;
    private int eventFired;

    private ClientConnection(TcpClient socket, string username)
    {
        this.socket = socket;
        this.stream = socket.GetStream();
        Username = username;
    }

    public string Username { get; }

    /// <summary>The underlying TCP socket (e.g. to inspect <see cref="TcpClient.NoDelay"/>).</summary>
    public TcpClient Socket => socket;

    public NetworkStream Stream => stream;

    public bool IsConnected
    {
        get
        {
            lock (sync)
            {
                return connected;
            }
        }
    }

    public (long received, long sent) TrafficBytes
    {
        get
        {
            lock (sync)
            {
                return (Interlocked.Read(ref receivedBytes), Interlocked.Read(ref sentBytes));
            }
        }
    }

    /// <summary>Raised exactly once when the connection ends (local disconnect, server close or network error).</summary>
    public event Action Disconnected;

    /// <summary>Connects synchronously, sends the login packet and starts the listener.</summary>
    public static ClientConnection Connect(string host, int port, string username)
    {
        var socket = CreateConnectedSocket(host, port);
        var connection = new ClientConnection(socket, username);
        try
        {
            connection.SendLogin();
        }
        catch
        {
            connection.Dispose();
            throw;
        }
        lock (connection.sync)
        {
            connection.connected = true;
        }
        new Thread(connection.Listen) { IsBackground = true, Name = "ClientConnection listener" }.Start();
        return connection;
    }

    /// <summary>Asynchronous <see cref="Connect(string, int, string)"/>.</summary>
    public static async Task<ClientConnection> ConnectAsync(string host, int port, string username,
        CancellationToken cancellationToken = default)
    {
        var socket = new TcpClient { NoDelay = true };
        try
        {
            await socket.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
        var connection = new ClientConnection(socket, username);
        try
        {
            connection.SendLogin();
        }
        catch
        {
            connection.Dispose();
            throw;
        }
        lock (connection.sync)
        {
            connection.connected = true;
        }
        new Thread(connection.Listen) { IsBackground = true, Name = "ClientConnection listener" }.Start();
        return connection;
    }

    public bool TrySend(NetworkPacket packet)
    {
        if (packet is null)
            throw new ArgumentNullException(nameof(packet));
        if (!IsConnected)
            return false;
        try
        {
            stream.SendPacket(packet);
        }
        catch (IOException)
        {
            return false;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
        Interlocked.Add(ref sentBytes, 3 + packet.Data.Length);
        return true;
    }

    public bool TryReceive(out NetworkPacket packet)
    {
        if (!packets.TryDequeue(out packet)) return false;
        packetSlots.Release();
        return true;
    }

    /// <summary>Closes the connection, drops queued packets and raises <see cref="Disconnected"/> once.</summary>
    public void Disconnect()
    {
        if (ShutdownConnection())
            RaiseDisconnected();
    }

    public void Dispose() => Disconnect();

    private static TcpClient CreateConnectedSocket(string host, int port)
    {
        var socket = new TcpClient { NoDelay = true };
        try
        {
            socket.Connect(host, port);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
        return socket;
    }

    private void SendLogin()
    {
        var login = new NetworkPacket(0, Encoding.UTF8.GetBytes(Username));
        stream.SendPacket(login);
        Interlocked.Add(ref sentBytes, 3 + login.Data.Length);
    }

    private void Listen()
    {
        try
        {
            while (IsConnected && socket.Connected)
            {
                if (stream.HandlePacket() is not NetworkPacket packet)
                {
                    Console.WriteLine("Disconnected from server.");
                    break;
                }
                Interlocked.Add(ref receivedBytes, 3 + packet.Data.Length);
                while (!packetSlots.Wait(100))
                    if (!IsConnected) return;
                lock (sync)
                {
                    if (!connected)
                    {
                        packetSlots.Release();
                        return;
                    }
                    packets.Enqueue(packet);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("Listener error: " + ex.Message);
        }
        finally
        {
            if (ShutdownConnection())
                RaiseDisconnected();
        }
    }

    /// <summary>Idempotent shutdown. Returns true when this call ended a live connection.</summary>
    private bool ShutdownConnection()
    {
        bool fire;
        lock (sync)
        {
            fire = connected;
            connected = false;
            while (packets.TryDequeue(out _)) packetSlots.Release();
        }
        socket.Close();
        return fire;
    }

    private void RaiseDisconnected()
    {
        if (Interlocked.Exchange(ref eventFired, 1) == 0)
        {
            Disconnected?.Invoke();
        }
    }
}