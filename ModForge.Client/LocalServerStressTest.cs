using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Client;

public sealed class LocalServerStressTest
{
    public const int MaxPlayerCount = 200;
    private const int TickMilliseconds = 100;

    private int playerCount;
    private sealed class Bot
    {
        public Bot(ClientConnection connection, int seed)
        {
            Connection = connection;
            Seed = seed;
        }

        public ClientConnection Connection { get; }
        public int Seed { get; }
        public bool CountedAsConnected;
    }

    private readonly object botsLock = new();
    private readonly List<Bot> bots = new();
    private CancellationTokenSource cancellation;
    private int running;
    private int connected;
    private int ready;
    private string phase = "Idle";

    public bool IsRunning => Volatile.Read(ref running) != 0;
    public string Status => $"{Volatile.Read(ref phase)}: {Volatile.Read(ref connected)}/{playerCount} connected, " +
        $"{Volatile.Read(ref ready)}/{playerCount} ready";

    public void Start(IPAddress address, int port, int playerCount)
    {
        if (address == null || !IPAddress.IsLoopback(address))
            throw new ArgumentException("The stress test only supports loopback addresses.", nameof(address));
        if (port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port), "Port must be between 1 and 65535.");
        if (playerCount is < 1 or > MaxPlayerCount)
            throw new ArgumentOutOfRangeException(nameof(playerCount),
                $"Bot count must be between 1 and {MaxPlayerCount}.");
        if (Interlocked.CompareExchange(ref running, 1, 0) != 0)
            throw new InvalidOperationException("The local stress test is already running.");

        this.playerCount = playerCount;
        Volatile.Write(ref connected, 0);
        Volatile.Write(ref ready, 0);
        Volatile.Write(ref phase, "Connecting");
        cancellation = new CancellationTokenSource();
        _ = RunAsync(address, port, cancellation.Token);
    }

    public void Stop()
    {
        var current = cancellation;
        if (current == null) return;
        Volatile.Write(ref phase, "Stopping");
        try { current.Cancel(); }
        catch (ObjectDisposedException) { return; }
        lock (botsLock)
            foreach (var bot in bots)
                bot.Connection.Dispose();
    }

    private async Task RunAsync(IPAddress address, int port, CancellationToken cancellationToken)
    {
        var workers = new List<Task>(playerCount);
        string runId = Guid.NewGuid().ToString("N")[..8];
        long runSeed = Random.Shared.NextInt64();
        try
        {
            for (int index = 0; index < playerCount; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await ThrowIfWorkerStoppedAsync(workers);
                var connection = await ClientConnection.ConnectAsync(address.ToString(), port, $"Stress{runId}{index:D3}", cancellationToken);
                var bot = new Bot(connection, unchecked((int)(runSeed + index * 7_919L)));
                lock (botsLock) bots.Add(bot);
                bot.CountedAsConnected = true;
                Interlocked.Increment(ref connected);
                workers.Add(RunBotAsync(bot, index, cancellationToken));

                if (index + 1 < playerCount)
                    await Task.Delay(500, cancellationToken);
            }

            Volatile.Write(ref phase, "Running");
            var stoppedWorker = await Task.WhenAny(workers);
            await stoppedWorker;
            throw new IOException("A simulated player stopped unexpectedly.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Volatile.Write(ref phase, "Stopped");
        }
        catch (Exception exception)
        {
            Volatile.Write(ref phase, $"Failed ({exception.Message})");
            Console.Error.WriteLine($"Local server stress test failed: {exception}");
        }
        finally
        {
            var current = Interlocked.Exchange(ref cancellation, null);
            try { current?.Cancel(); }
            catch (ObjectDisposedException) { }
            lock (botsLock)
            {
                foreach (var bot in bots)
                {
                    bot.Connection.Dispose();
                    if (bot.CountedAsConnected)
                    {
                        bot.CountedAsConnected = false;
                        Interlocked.Decrement(ref connected);
                    }
                }
                bots.Clear();
            }

            current?.Dispose();
            Interlocked.Exchange(ref ready, 0);
            Interlocked.Exchange(ref running, 0);
        }
    }

    private async Task RunBotAsync(Bot bot, int index, CancellationToken cancellationToken)
    {
        var initial = (await ReceiveAsync(bot.Connection, packet => packet.Code == 5,
            TimeSpan.FromSeconds(15), cancellationToken)).AsType<PlayerTransformData>();
        int chunkX = (int)Math.Floor(initial.PositionX / WorldSettings.ChunkSize);
        int chunkY = (int)Math.Floor(initial.PositionY / WorldSettings.ChunkSize);
        int chunkZ = (int)Math.Floor(initial.PositionZ / WorldSettings.ChunkSize);
        byte[] chunkRequest = ChunkBatchProtocol.WriteRequest(
            [new ChunkRequestData { X = chunkX, Y = chunkY, Z = chunkZ }]);
        Send(bot, ChunkBatchProtocol.RequestCode, chunkRequest, cancellationToken);
        await ReceiveAsync(bot.Connection, packet => packet.Code == ChunkBatchProtocol.ResponseCode ||
            packet.Code == ChunkBatchProtocol.EmptyChunksCode, TimeSpan.FromSeconds(30), cancellationToken);
        Interlocked.Increment(ref ready);

        var rng = new Random(bot.Seed);
        float step = 0.15f + (float)rng.NextDouble() * 0.30f; // 1.5-4.5 blocks/s at the 100 ms tick
        (float targetX, float targetZ) = NewTarget(initial.PositionX, initial.PositionZ, rng);
        int standing = 0;
        int tick = 0;
        while (true)
        {
            await Task.Delay(TickMilliseconds, cancellationToken);
            Drain(bot.Connection);
            if (!bot.Connection.IsConnected)
                throw new IOException("The server closed a stress-test connection.");

            if (standing > 0)
            {
                standing--;
            }
            else
            {
                float dx = targetX - initial.PositionX;
                float dz = targetZ - initial.PositionZ;
                float distance = MathF.Sqrt(dx * dx + dz * dz);
                if (distance < 0.5f)
                {
                    (targetX, targetZ) = NewTarget(initial.PositionX, initial.PositionZ, rng);
                }
                else
                {
                    float advance = MathF.Min(distance, step);
                    initial.PositionX += dx / distance * advance;
                    initial.PositionZ += dz / distance * advance;
                    initial.RotationY = (float)MathF.Atan2(dz, dx);
                }
                if (rng.NextDouble() < 0.05)
                    standing = 1 + rng.Next(5);
            }

            var transform = new PlayerTransformData
            {
                PositionX = initial.PositionX,
                PositionY = initial.PositionY,
                PositionZ = initial.PositionZ,
                RotationX = 0,
                RotationY = initial.RotationY
            };
            Send(bot, 2, transform.Serialize(), cancellationToken);

            if (tick % 20 == 0)
            {
                var request = new BlockInteractionRequest(BlockInteractionProtocol.Place,
                    chunkX * WorldSettings.ChunkSize + WorldSettings.ChunkSize - 1,
                    chunkY * WorldSettings.ChunkSize + WorldSettings.ChunkSize - 1,
                    chunkZ * WorldSettings.ChunkSize + WorldSettings.ChunkSize - 1, 0, 0);
                Send(bot, BlockInteractionProtocol.RequestCode, BlockInteractionProtocol.WriteRequest(request), cancellationToken);
            }

            tick++;
        }
    }

    private static async Task ThrowIfWorkerStoppedAsync(IReadOnlyList<Task> workers)
    {
        foreach (var worker in workers)
        {
            if (!worker.IsCompleted) continue;
            await worker;
            throw new IOException("A simulated player stopped unexpectedly.");
        }
    }

    private static (float x, float z) NewTarget(float x, float z, Random rng)
    {
        float angle = (float)(rng.NextDouble() * MathF.Tau);
        float radius = 2f + (float)rng.NextDouble() * 6f; // 2-8 blocks around the spawn
        return (x + MathF.Cos(angle) * radius, z + MathF.Sin(angle) * radius);
    }

    private static void Send(Bot bot, byte code, byte[] data, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!bot.Connection.TrySend(new NetworkPacket(code, data)))
            throw new IOException("Failed to send a stress-test packet.");
    }

    private static void Drain(ClientConnection connection)
    {
        while (connection.TryReceive(out _)) { }
    }

    private static async Task<NetworkPacket> ReceiveAsync(ClientConnection connection,
        Func<NetworkPacket, bool> match, TimeSpan timeout, CancellationToken cancellationToken)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (connection.TryReceive(out var packet) && match(packet))
                return packet;
            if (!connection.IsConnected)
                throw new IOException("The server closed a stress-test connection.");
            if (DateTime.UtcNow >= deadline)
                throw new TimeoutException("Timed out waiting for a stress-test packet.");
            await Task.Delay(25, cancellationToken);
        }
    }
}
