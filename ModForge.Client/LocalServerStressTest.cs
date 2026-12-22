using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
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
        public readonly TcpClient Client = new() { NoDelay = true };
        public readonly TaskCompletionSource<PlayerTransformData> InitialTransform =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<bool> ChunkReady =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task ReceiveTask = Task.CompletedTask;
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
                bot.Client.Dispose();
    }

    private async Task RunAsync(IPAddress address, int port, CancellationToken cancellationToken)
    {
        var workers = new List<Task>(playerCount);
        string runId = Guid.NewGuid().ToString("N")[..8];
        try
        {
            for (int index = 0; index < playerCount; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await ThrowIfWorkerStoppedAsync(workers);
                var bot = new Bot();
                lock (botsLock) bots.Add(bot);
                await bot.Client.ConnectAsync(address, port).WaitAsync(cancellationToken);
                var stream = bot.Client.GetStream();
                string username = $"Stress{runId}{index:D3}";
                await SendPacketAsync(stream, 0, Encoding.UTF8.GetBytes(username), cancellationToken);
                bot.CountedAsConnected = true;
                Interlocked.Increment(ref connected);
                bot.ReceiveTask = ReadPacketsAsync(bot, cancellationToken);
                workers.Add(RunBotAsync(bot, index, cancellationToken));

                if (index + 1 < playerCount)
                    await Task.Delay(50, cancellationToken);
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
                    bot.Client.Dispose();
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
        var initial = await bot.InitialTransform.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        int chunkX = (int)Math.Floor(initial.PositionX / WorldSettings.ChunkSize);
        int chunkY = (int)Math.Floor(initial.PositionY / WorldSettings.ChunkSize);
        int chunkZ = (int)Math.Floor(initial.PositionZ / WorldSettings.ChunkSize);
        byte[] chunkRequest = ChunkBatchProtocol.WriteRequest(
            [new ChunkRequestData { X = chunkX, Y = chunkY, Z = chunkZ }]);
        await SendPacketAsync(bot.Client.GetStream(), ChunkBatchProtocol.RequestCode, chunkRequest, cancellationToken);
        await bot.ChunkReady.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        Interlocked.Increment(ref ready);

        int tick = 0;
        float phase = index * 0.17f;
        while (true)
        {
            await Task.Delay(TickMilliseconds, cancellationToken);
            if (bot.ReceiveTask.IsCompleted)
                await bot.ReceiveTask;

            float angle = (tick * 0.08f + phase) % MathF.Tau;
            var transform = new PlayerTransformData
            {
                PositionX = initial.PositionX + MathF.Cos(angle) * 0.25f,
                PositionY = initial.PositionY,
                PositionZ = initial.PositionZ + MathF.Sin(angle) * 0.25f,
                RotationX = 0,
                RotationY = angle
            };
            await SendPacketAsync(bot.Client.GetStream(), 2, transform.Serialize(), cancellationToken);

            if (tick % 20 == 0)
            {
                var request = new BlockInteractionRequest(BlockInteractionProtocol.Place,
                    chunkX * WorldSettings.ChunkSize + WorldSettings.ChunkSize - 1,
                    chunkY * WorldSettings.ChunkSize + WorldSettings.ChunkSize - 1,
                    chunkZ * WorldSettings.ChunkSize + WorldSettings.ChunkSize - 1, 0, 0);
                await SendPacketAsync(bot.Client.GetStream(), BlockInteractionProtocol.RequestCode,
                    BlockInteractionProtocol.WriteRequest(request), cancellationToken);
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

    private static async Task ReadPacketsAsync(Bot bot, CancellationToken cancellationToken)
    {
        try
        {
            var stream = bot.Client.GetStream();
            byte[] header = new byte[3];
            while (await ReadExactAsync(stream, header, cancellationToken))
            {
                byte code = header[0];
                int length = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(1));
                byte[] data = new byte[length];
                if (!await ReadExactAsync(stream, data, cancellationToken)) break;

                if (code == 5)
                {
                    var transform = new PlayerTransformData();
                    transform.Deserialize(data);
                    bot.InitialTransform.TrySetResult(transform);
                }
                else if (code == ChunkBatchProtocol.ResponseCode ||
                         code == ChunkBatchProtocol.EmptyChunksCode)
                    bot.ChunkReady.TrySetResult(true);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or SocketException)
        {
            Console.Error.WriteLine($"Stress-test connection ended: {exception.Message}");
            bot.InitialTransform.TrySetException(exception);
            bot.ChunkReady.TrySetException(exception);
        }
        finally
        {
            var error = new IOException("The server closed a stress-test connection.");
            bot.InitialTransform.TrySetException(error);
            bot.ChunkReady.TrySetException(error);
        }
    }

    private static async Task<bool> ReadExactAsync(NetworkStream stream, byte[] buffer,
        CancellationToken cancellationToken)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset), cancellationToken);
            if (read == 0) return false;
            offset += read;
        }
        return true;
    }

    private static async Task SendPacketAsync(NetworkStream stream, byte code, byte[] data,
        CancellationToken cancellationToken)
    {
        if (data.Length > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(data), "Packet data exceeds the protocol size limit.");
        byte[] packet = new byte[3 + data.Length];
        packet[0] = code;
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), (ushort)data.Length);
        data.CopyTo(packet, 3);
        await stream.WriteAsync(packet, cancellationToken);
    }
}
