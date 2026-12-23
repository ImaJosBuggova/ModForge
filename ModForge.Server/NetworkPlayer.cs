using System.Net.Sockets;
using System.Diagnostics;
using ModForge.Server.Model;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Server;

public class NetworkPlayer
{
    private static int nextId;
    private readonly long[] lastPacketTicks = new long[byte.MaxValue + 1];
    public readonly int Id = Interlocked.Increment(ref nextId);
    public readonly TcpClient Client;
    public readonly CountingNetworkStream Stream;
    public GameContext? DbContext { get; set; }

    /// <summary>Traffic of this connection: bytes received (client upload) and sent (client download).</summary>
    public (long received, long sent) TrafficBytes => ((received: Stream.BytesRead, sent: Stream.BytesWritten));

    public NetworkPlayer(TcpClient client)
    {
        client.NoDelay = true;
        Client = client;
        Stream = new CountingNetworkStream(client.Client);
    }
    public Player? Player { get; set; }
    public bool Connected => Client.Connected;
    public bool HasTransform { get; set; }
    public PlayerTransformData Transform { get; set; } = new();
    public int RenderDistance { get; internal set; } = WorldSettings.MinProtocolDistance;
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