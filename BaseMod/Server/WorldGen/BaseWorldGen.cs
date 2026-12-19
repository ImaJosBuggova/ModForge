using ModForge.Server;
using ModForge.Core;
using ModForge.Server.Model;

namespace BaseMod.Server;

public class BaseWorldGen : WorldGen
{
    private const string Grass = "BaseMod.Client.GrassBlock";
    private const string Dirt = "BaseMod.Client.DirtBlock";
    private const string Stone = "BaseMod.Client.StoneBlock";
    private const string Log = "BaseMod.Client.LogBlock";
    private const string Leaves = "BaseMod.Client.LeavesBlock";
    private const int TreeCellSize = 10;
    private const int CrownRadius = 2;

    public override List<Block> GetChunkBlocks(int chunkX, int chunkY, int chunkZ)
    {
        int size = WorldSettings.ChunkSize;
        int bottom = chunkY * size;
        int left = chunkX * size;
        int back = chunkZ * size;
        var blocks = new List<Block>();
        var heights = new int[size + 2, size + 2];
        for (int x = 0; x < size + 2; x++)
        for (int z = 0; z < size + 2; z++)
            heights[x, z] = Height(left + x - 1, back + z - 1);

        int HeightAt(int x, int z) => heights[x - left + 1, z - back + 1];
        var trees = TreeBlocks(left - 1, left + size, back - 1, back + size);

        bool IsSolid(int x, int y, int z) => y <= HeightAt(x, z) || trees.ContainsKey((x, y, z));
        bool IsSurface(int x, int y, int z) =>
            !IsSolid(x, y + 1, z) || !IsSolid(x - 1, y, z) || !IsSolid(x + 1, y, z) ||
            !IsSolid(x, y, z - 1) || !IsSolid(x, y, z + 1);

        for (int x = 0; x < size; x++)
        for (int z = 0; z < size; z++)
        {
            int worldX = chunkX * size + x;
            int worldZ = chunkZ * size + z;
            int height = HeightAt(worldX, worldZ);
            int lowestVisible = Math.Min(Math.Min(HeightAt(worldX - 1, worldZ), HeightAt(worldX + 1, worldZ)),
                Math.Min(HeightAt(worldX, worldZ - 1), HeightAt(worldX, worldZ + 1))) + 1;
            for (int y = 0; y < size && bottom + y <= height; y++)
            {
                int worldY = bottom + y;
                blocks.Add(new Block
                {
                    X = (byte)x,
                    Y = (byte)y,
                    Z = (byte)z,
                    Type = worldY == height ? Grass : worldY >= height - 3 ? Dirt : Stone,
                    Surface = (worldY == height || worldY >= lowestVisible) &&
                        IsSurface(worldX, worldY, worldZ)
                });
            }
        }

        foreach (var (position, type) in trees)
        {
            var (x, y, z) = position;
            if (x < left || x >= left + size || y < bottom || y >= bottom + size ||
                z < back || z >= back + size) continue;
            blocks.Add(new Block
            {
                X = (byte)(x - left), Y = (byte)(y - bottom), Z = (byte)(z - back),
                Type = type, Surface = IsSurface(x, y, z)
            });
        }

        return blocks;
    }

    public override (int x, int y, int z) GetSpawnPosition() => (0, 1, 0);

    private static Dictionary<(int x, int y, int z), string> TreeBlocks(int minX, int maxX, int minZ, int maxZ)
    {
        var blocks = new Dictionary<(int, int, int), string>();
        for (int cellX = FloorDiv(minX - CrownRadius, TreeCellSize);
             cellX <= FloorDiv(maxX + CrownRadius, TreeCellSize); cellX++)
        for (int cellZ = FloorDiv(minZ - CrownRadius, TreeCellSize);
             cellZ <= FloorDiv(maxZ + CrownRadius, TreeCellSize); cellZ++)
        {
            uint hash = TreeHash(cellX, cellZ);
            if (hash % 3 != 0) continue;
            // The inset guarantees that crowns in adjacent cells cannot overlap.
            int x = cellX * TreeCellSize + 2 + (int)((hash >> 3) % 6);
            int z = cellZ * TreeCellSize + 2 + (int)((hash >> 11) % 6);
            if ((double)x * x + (double)z * z < 12 * 12) continue;
            int ground = Height(x, z);
            int trunkHeight = 4 + (int)((hash >> 19) & 1);
            for (int y = ground + 1; y <= ground + trunkHeight; y++)
                blocks.Add((x, y, z), Log);
            for (int dy = -2; dy <= 1; dy++)
            for (int dx = -CrownRadius; dx <= CrownRadius; dx++)
            for (int dz = -CrownRadius; dz <= CrownRadius; dz++)
            {
                int radius = dy == 1 ? 1 : CrownRadius;
                if (Math.Abs(dx) > radius || Math.Abs(dz) > radius) continue;
                int leafX = x + dx, leafY = ground + trunkHeight + dy, leafZ = z + dz;
                if (leafY > Height(leafX, leafZ))
                    blocks.TryAdd((leafX, leafY, leafZ), Leaves);
            }
        }
        return blocks;
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : (int)(((long)value - divisor + 1) / divisor);

    private static uint TreeHash(int x, int z)
    {
        uint hash = unchecked((uint)x * 0x8da6b343u + (uint)z * 0xd8163841u + 0x68bc21ebu);
        hash ^= hash >> 16;
        hash = unchecked(hash * 0x7feb352du);
        hash ^= hash >> 15;
        hash = unchecked(hash * 0x846ca68bu);
        return hash ^ (hash >> 16);
    }

    private static int Height(int x, int z)
    {
        double distance = Math.Sqrt((double)x * x + (double)z * z);
        double spawnBlend = Math.Clamp((distance - 6) / 12, 0, 1);
        double noise = Perlin(x / 48.0, z / 48.0) * 10 + Perlin(x / 19.0, z / 19.0) * 4;
        return (int)Math.Round(noise * spawnBlend);
    }

    private static double Perlin(double x, double z)
    {
        int left = (int)Math.Floor(x);
        int back = (int)Math.Floor(z);
        double dx = x - left;
        double dz = z - back;
        double u = Fade(dx);
        double v = Fade(dz);
        double first = Lerp(Gradient(left, back, dx, dz), Gradient(left + 1, back, dx - 1, dz), u);
        double second = Lerp(Gradient(left, back + 1, dx, dz - 1),
            Gradient(left + 1, back + 1, dx - 1, dz - 1), u);
        return Lerp(first, second, v);
    }

    private static double Gradient(int x, int z, double dx, double dz)
    {
        uint hash = unchecked((uint)x * 0x8da6b343u + (uint)z * 0xd8163841u + 0xcb1ab31fu);
        hash ^= hash >> 13;
        hash *= 0x85ebca6bu;
        return (hash & 7) switch
        {
            0 => dx + dz,
            1 => dx - dz,
            2 => -dx + dz,
            3 => -dx - dz,
            4 => dx,
            5 => -dx,
            6 => dz,
            _ => -dz
        };
    }

    private static double Fade(double value) => value * value * value * (value * (value * 6 - 15) + 10);
    private static double Lerp(double first, double second, double amount) => first + (second - first) * amount;
}