using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using ModForge.Core.Network;

namespace ModForge.Client.World;

internal sealed class IncomingPackets
{
    private const int MaxPendingPackets = 64;
    private const int MaxChunkTasks = 2;
    private readonly Queue<(NetworkPacket packet, Task<ChunkData[]> chunks)> pending = new();
    private int chunkTasks;

    internal bool TryReceive(out NetworkPacket packet, out ChunkData[] chunks)
    {
        while (true)
        {
            while (pending.Count < MaxPendingPackets && chunkTasks < MaxChunkTasks &&
                   Client.TryReceive(out var received))
            {
                Task<ChunkData[]> task = null;
                if (received.Code == 1 || received.Code == ChunkBatchProtocol.ResponseCode)
                {
                    task = Task.Run(() => DecodeChunks(received));
                    chunkTasks++;
                }
                pending.Enqueue((received, task));
            }

            if (!pending.TryPeek(out var next) || (next.chunks != null && !next.chunks.IsCompleted))
            {
                packet = default;
                chunks = null;
                return false;
            }
            pending.Dequeue();
            packet = next.packet;
            chunks = null;
            if (next.chunks == null) return true;
            chunkTasks--;
            chunks = next.chunks.GetAwaiter().GetResult();
            if (chunks != null) return true;
        }
    }

    private static ChunkData[] DecodeChunks(NetworkPacket packet)
    {
        try
        {
            byte[][] snapshots;
            if (packet.Code == 1) snapshots = [packet.Data];
            else if (!ChunkBatchProtocol.TryReadResponse(packet.Data, out snapshots))
            {
                Console.Error.WriteLine("Invalid chunk batch response.");
                return null;
            }
            var result = new ChunkData[snapshots.Length];
            for (int i = 0; i < snapshots.Length; i++)
            {
                result[i] = new ChunkData();
                result[i].Deserialize(snapshots[i]);
            }
            return result;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or
                                           OverflowException or NotSupportedException)
        {
            Console.Error.WriteLine($"Invalid chunk response: {exception.Message}");
            return null;
        }
    }
}
