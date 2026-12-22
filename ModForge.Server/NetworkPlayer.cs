using System.Net.Sockets;
using ModForge.Server.Model;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Server;

public class NetworkPlayer
{
    private static int nextId;
    public readonly int Id = Interlocked.Increment(ref nextId);
    public readonly TcpClient Client;
    public readonly NetworkStream Stream;

    public NetworkPlayer(TcpClient client)
    {
        client.NoDelay = true;
        Client = client;
        Stream = client.GetStream();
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
    public double MovementCredit { get; set; } = 0.75;
    public double UpCredit { get; set; } = 0.5;
    public double DownCredit { get; set; } = 0.5;
    public float GroundHeight { get; set; }
    public bool AwaitingCorrection { get; set; }
    public int CorrectionId { get; set; }

    private static StatCollection CreateStats()
    {
        var stats = new StatCollection();
        stats.Add("Health", 20);
        stats.Add("MaxHealth", 20);
        return stats;
    }
}