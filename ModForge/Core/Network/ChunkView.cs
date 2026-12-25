namespace ModForge.Core.Network;

/// <summary>View rule shared by client and server, so both agree on which chunks get streamed.</summary>
public static class ChunkView
{
    public const int NearChunks = 2;
    private static readonly byte[] LodCellSizes = [1, 2, 4];
    // Wider than the camera frustum so small head turns do not show holes.
    private const double HalfAngle = 55 * Math.PI / 180;

    /// <summary>A zero direction means no view filtering.</summary>
    public static bool IsVisible((int x, int y, int z) chunk, (int x, int y, int z) center,
        (float x, float y, float z) forward)
    {
        double x = (double)chunk.x - center.x, y = (double)chunk.y - center.y, z = (double)chunk.z - center.z;
        if (Math.Abs(x) <= NearChunks && Math.Abs(y) <= NearChunks && Math.Abs(z) <= NearChunks) return true;
        double length = Math.Sqrt((double)forward.x * forward.x + (double)forward.y * forward.y +
            (double)forward.z * forward.z);
        if (!(length > 0)) return true;
        double along = (x * forward.x + y * forward.y + z * forward.z) / length;
        double across = Math.Sqrt(Math.Max(0, x * x + y * y + z * z - along * along));
        // In chunk units: the player may be anywhere in the center chunk, and chunks have volume.
        return across * Math.Cos(HalfAngle) - along * Math.Sin(HalfAngle) <= Math.Sqrt(3);
    }

    /// <summary>Chunks up to this distance keep full detail; LOD starts at half the render distance.</summary>
    public static int FullDetailChunks(int renderDistance) =>
        Math.Max(NearChunks, Math.Clamp(renderDistance, WorldSettings.MinProtocolDistance, WorldSettings.MaxRenderDistance) / 2);

    /// <summary>Returns the world-space width of one streamed LOD cell.</summary>
    public static byte LodCellSize(int distance, int renderDistance)
    {
        renderDistance = Math.Clamp(renderDistance, WorldSettings.MinProtocolDistance, WorldSettings.MaxRenderDistance);
        int full = FullDetailChunks(renderDistance);
        if (distance <= full || distance > renderDistance) return 1;

        int span = renderDistance - full;
        int tier = Math.Min(LodCellSizes.Length - 1,
            ((distance - full) * (LodCellSizes.Length - 1) + span - 1) / span);
        return LodCellSizes[tier];
    }

    /// <summary>Applies a one-chunk outward hysteresis when downgrading an already streamed chunk.</summary>
    public static byte LodCellSizeWithHysteresis(int distance, int renderDistance, byte currentCellSize)
    {
        byte desired = LodCellSize(distance, renderDistance);
        if (desired <= currentCellSize || !LodCellSizes.Contains(currentCellSize)) return desired;

        int full = FullDetailChunks(renderDistance);
        int span = Math.Clamp(renderDistance, WorldSettings.MinProtocolDistance, WorldSettings.MaxRenderDistance) - full;
        int tier = Array.IndexOf(LodCellSizes, desired);
        int firstDistance = full + ((tier - 1) * span) / (LodCellSizes.Length - 1) + 1;
        return distance <= firstDistance + 1 ? currentCellSize : desired;
    }
    /// <summary>Compacts a full-detail snapshot to one representative occupied block per LOD cell.</summary>
    public static void Downsample(ChunkData data, byte cellSize)
    {
        if (cellSize is not (2 or 4 or 8 or 16)) throw new ArgumentOutOfRangeException(nameof(cellSize));
        var compactTypes = new List<string>();
        var typeIndices = new Dictionary<byte, byte>();
        var compactBlocks = new List<BlockData>();
        foreach (var cell in data.Blocks.GroupBy(block =>
                     (X: block.X / cellSize, Y: block.Y / cellSize, Z: block.Z / cellSize)))
        {
            var surface = cell.Where(block => block.Surface).ToArray();
            var candidates = surface.Length > 0 ? surface : cell.ToArray();
            var representative = candidates.GroupBy(block => block.T)
                .OrderByDescending(group => group.Count())
                .ThenBy(group => data.TypeSet[group.Key], StringComparer.Ordinal).First().First();
            if (!typeIndices.TryGetValue(representative.T, out byte typeIndex))
            {
                typeIndex = checked((byte)compactTypes.Count);
                typeIndices.Add(representative.T, typeIndex);
                compactTypes.Add(data.TypeSet[representative.T]);
            }
            compactBlocks.Add(new BlockData
            {
                X = (byte)(cell.Key.X * cellSize),
                Y = (byte)(cell.Key.Y * cellSize),
                Z = (byte)(cell.Key.Z * cellSize),
                T = typeIndex,
                Surface = true
            });
        }
        data.TypeSet = [.. compactTypes];
        data.Blocks = [.. compactBlocks];
        data.LodCellSize = cellSize;
    }

}
