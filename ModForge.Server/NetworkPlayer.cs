using System.Net.Sockets;
using System.Diagnostics;
using System.Threading.Channels;
using ModForge.Server.Model;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Server;

public class NetworkPlayer
{
    private static int nextId;
    private readonly long[] lastPacketTicks = new long[byte.MaxValue + 1];
    private readonly Channel<NetworkPacket> sendQueue;
    private Thread? writerThread;
    private int writeFailed;
    public readonly int Id = Interlocked.Increment(ref nextId);
    public readonly TcpClient Client;
    public readonly CountingNetworkStream Stream;
    public GameContext? DbContext { get; set; }

    /// <summary>Traffic of this connection: bytes received (client upload) and sent (client download).</summary>
    public (long received, long sent) TrafficBytes => ((received: Stream.BytesRead, sent: Stream.BytesWritten));

    /// <summary>True once a socket write failed and the connection is being torn down. Sends are no-ops after this.</summary>
    public bool WriteFailed => Volatile.Read(ref writeFailed) != 0;

    /// <summary>Stopwatch timestamp of the last time this player's replicated state was re-broadcast (throttle).</summary>
    public long LastStateBroadcastTicks { get; set; }

    public NetworkPlayer(TcpClient client)
    {
        client.NoDelay = true;
        // Escape valve: if the peer stops reading (buffer full), a write must not block
        // the writer thread forever. After this it throws, which we treat as a dead connection.
        client.SendTimeout = 5000;
        Client = client;
        Stream = new CountingNetworkStream(client.Client);
        // Bounded outbox: keeps memory in check if the writer can't keep up. With DropOldest we
        // drop the stalest queued packet (keep the freshest state) rather than blocking the caller.
        sendQueue = Channel.CreateBounded<NetworkPacket>(new BoundedChannelOptions(2048)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });
    }

    /// <summary>
    /// Enqueues a packet for the per-connection writer thread. Never blocks on the socket, so the
    /// calling (reader/logic) thread is never stalled by a slow or dead client. Returns false when the
    /// connection is already closed/failed and the packet was not queued.
    /// </summary>
    public bool Send(NetworkPacket packet)
    {
        if (WriteFailed || !Client.Connected || packet is null) return false;
        return sendQueue.Writer.TryWrite(packet);
    }

    /// <summary>Starts the dedicated writer thread. Safe to call more than once; only the first call starts a thread.</summary>
    public void StartWriter()
    {
        if (writerThread != null) return;
        writerThread = new Thread(WriterLoop) { IsBackground = true, Name = $"NetWriter-{Id}" };
        writerThread.Start();
    }

    /// <summary>Completes the send queue and waits (up to 2s) for the writer to drain and exit.</summary>
    public void StopWriter()
    {
        sendQueue.Writer.TryComplete();
        var thread = Interlocked.Exchange(ref writerThread, null);
        thread?.Join(TimeSpan.FromSeconds(2));
    }

    private void WriterLoop()
    {
        try
        {
            // Block the writer thread until the async drain completes (i.e. until StopWriter()
            // calls TryComplete AND the channel is empty). ReadAllAsync waits for each packet to be
            // enqueued, so the thread lives for the whole connection and drains every packet in FIFO
            // order. A plain `while (reader.TryRead(...))` would drain only what is present at that
            // instant and then exit, silently dropping everything enqueued afterwards — the reason
            // the transform/servertick/health login packets were never sent.
            RunDrainAsync().GetAwaiter().GetResult();
        }
        catch (IOException)
        {
            FailWrite();
        }
        catch (ObjectDisposedException)
        {
            FailWrite();
        }
    }

    private async Task RunDrainAsync()
    {
        await foreach (NetworkPacket packet in sendQueue.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            Stream.SendPacket(packet);
        }
    }

    private void FailWrite()
    {
        if (Interlocked.Exchange(ref writeFailed, 1) == 0)
        {
            // One line, then stop. The reader loop will observe Connected==false and exit, and the
            // server cleanup closes the socket. We must NOT spam on every subsequent send.
            Console.WriteLine($"Connection {Id} failed to write; closing.");
            try { Client.Close(); } catch { }
        }
    }
    public Player? Player { get; set; }
    public bool Connected => Client.Connected;
    public bool HasTransform { get; set; }
    public PlayerTransformData Transform { get; set; } = new();
    public int RenderDistance { get; internal set; } = WorldSettings.MinRenderDistance;
    public byte SelectedHotbarSlot { get; internal set; }
    public string HeldItemId { get; internal set; } = "";
    public HashSet<int> VisiblePlayers { get; } = [];
    public HashSet<int> VisibleSleepers { get; } = [];
    public StatCollection Stats { get; } = CreateStats();
    public float FallStartY { get; set; }
    public DateTime LastAttackUtc { get; set; } = DateTime.MinValue;
    public long LastMovementTicks { get; set; }
    public long LastMineTicks { get; set; }
    public long LastTransformSaveTicks { get; set; }
    public double MovementCredit { get; set; } = 0.75;
    public double UpCredit { get; set; } = 0.5;
    public double DownCredit { get; set; } = 0.5;
    public float GroundHeight { get; set; }
    public bool AwaitingCorrection { get; set; }
    public int CorrectionId { get; set; }

    public bool TryAcceptPacket(byte code, int ticksPerSecond)
    {
        if (code is 1 or ChunkBatchProtocol.RequestCode or ChunkBatchProtocol.AreaCode or
            BlockInteractionProtocol.UnloadCode) return true;
        long now = Stopwatch.GetTimestamp();
        long interval = Math.Max(1, Stopwatch.Frequency / ticksPerSecond);
        long previous = lastPacketTicks[code];
        if (previous != 0 && now - previous < interval) return false;
        lastPacketTicks[code] = now;
        return true;
    }

    private static StatCollection CreateStats()
    {
        var stats = new StatCollection();
        stats.Add("Health", 20);
        stats.Add("MaxHealth", 20);
        return stats;
    }
}