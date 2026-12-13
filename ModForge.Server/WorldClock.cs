using System.Diagnostics;
using System.Text.Json;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Server;

public sealed class WorldClock
{
    public const int MinutesPerDay = 24 * 60;
    public const double DayLengthSeconds = MinutesPerDay;
    private readonly string path;
    private readonly Stopwatch elapsed = Stopwatch.StartNew();
    private double initialTime;
    private Timer? timer;
    private double lastSaveSeconds;
    private bool running;

    public double NormalizedTime
    {
        get
        {
            lock (Server.SyncRoot)
                return (initialTime + elapsed.Elapsed.TotalSeconds / DayLengthSeconds) % 1;
        }
    }

    public WorldClock(DirectoryInfo saveDirectory)
    {
        path = Path.Combine(saveDirectory.FullName, "world-time.json");
        initialTime = File.Exists(path) ? JsonSerializer.Deserialize<double>(File.ReadAllText(path)) : 0.35;
        if (!double.IsFinite(initialTime) || initialTime < 0 || initialTime >= 1)
            throw new InvalidDataException("Saved world time must be between 0 (inclusive) and 1 (exclusive).");
    }

    public void Start()
    {
        lock (Server.SyncRoot)
        {
            running = true;
            timer = new Timer(Tick, null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
        }
    }

    public void Stop()
    {
        running = false;
        timer?.Dispose();
        Save();
    }

    public void SendTo(NetworkPlayer player)
    {
        try { player.Stream.SendPacket(CreatePacket()); }
        catch (IOException ex) { Console.WriteLine($"Time sync to player {player.Id} failed: {ex.Message}"); }
        catch (ObjectDisposedException ex) { Console.WriteLine($"Time sync to player {player.Id} failed: {ex.Message}"); }
    }

    public void SetTime(double normalizedTime)
    {
        if (!double.IsFinite(normalizedTime) || normalizedTime < 0 || normalizedTime >= 1)
            throw new ArgumentOutOfRangeException(nameof(normalizedTime));
        lock (Server.SyncRoot)
        {
            initialTime = normalizedTime;
            elapsed.Restart();
            Save();
            foreach (var player in Server.Players.Keys.Where(player => player.Player != null && player.Connected))
                SendTo(player);
        }
    }

    private NetworkPacket CreatePacket() => new(WorldTimeData.PacketCode, new WorldTimeData
    {
        NormalizedTime = NormalizedTime,
        DayLengthSeconds = DayLengthSeconds
    }.Serialize());

    private void Tick(object? state)
    {
        lock (Server.SyncRoot)
        {
            if (!running) return;
            var packet = CreatePacket();
            foreach (var player in Server.Players.Keys.Where(player => player.Player != null && player.Connected))
            {
                try { player.Stream.SendPacket(packet); }
                catch (IOException ex) { Console.WriteLine($"Time sync to player {player.Id} failed: {ex.Message}"); }
                catch (ObjectDisposedException ex) { Console.WriteLine($"Time sync to player {player.Id} failed: {ex.Message}"); }
            }
            if (elapsed.Elapsed.TotalSeconds - lastSaveSeconds >= 30)
            {
                try { Save(); }
                catch (IOException ex) { Console.WriteLine($"Failed to save world time: {ex.Message}"); }
                catch (UnauthorizedAccessException ex) { Console.WriteLine($"Failed to save world time: {ex.Message}"); }
            }
        }
    }

    private void Save()
    {
        var time = NormalizedTime;
        var temporaryPath = path + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(time));
        File.Move(temporaryPath, path, true);
        lastSaveSeconds = elapsed.Elapsed.TotalSeconds;
    }
}