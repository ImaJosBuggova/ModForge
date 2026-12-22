using ModForge.Server;
using ModForge.Core;
using ModForge.Server.Model;
using BaseMod.Shared;

namespace BaseMod.Server;

public class BaseWorldGen : WorldGen
{
    private const string Grass = "BaseMod.Client.GrassBlock";
    private const string Dirt = "BaseMod.Client.DirtBlock";
    private const string Stone = "BaseMod.Client.StoneBlock";
    private const string Sand = "BaseMod.Client.SandBlock";
    private const string Sandstone = "BaseMod.Client.SandstoneBlock";
    private const string Gravel = "BaseMod.Client.GravelBlock";
    private const string Snow = "BaseMod.Client.SnowBlock";
    private const string Log = "BaseMod.Client.LogBlock";
    private const string Leaves = "BaseMod.Client.LeavesBlock";
    private const string BirchLog = "BaseMod.Client.BirchLogBlock";
    private const string BirchLeaves = "BaseMod.Client.BirchLeavesBlock";
    private const string SpruceLog = "BaseMod.Client.SpruceLogBlock";
    private const string SpruceLeaves = "BaseMod.Client.SpruceLeavesBlock";
    private const string Water = "BaseMod.Client.WaterBlock";
    private const int SeaLevel = -3;
    private const int TreeCellSize = 10;
    private const int CrownRadius = 2;
    // Perlin is bounded by 2: terrain is at most 28 + 48 + 6 = 82,
    // and the tallest tree crown is six blocks above its ground.
    private const int HighestGeneratedBlock = 88;

    public override List<Block> GetChunkBlocks(int chunkX, int chunkY, int chunkZ)
    {
        int size = WorldSettings.ChunkSize;
        int bottom = chunkY * size;
        int left = chunkX * size;
        int back = chunkZ * size;
        var blocks = new List<Block>();
        if (bottom > HighestGeneratedBlock) return blocks;
        var heights = new int[size + 2, size + 2];
        for (int x = 0; x < size + 2; x++)
        for (int z = 0; z < size + 2; z++)
            heights[x, z] = Height(left + x - 1, back + z - 1);

        int HeightAt(int x, int z) => heights[x - left + 1, z - back + 1];
        var trees = (long)bottom + size - 1 < SeaLevel
            ? new Dictionary<(int x, int y, int z), string>()
            : TreeBlocks(left - 1, left + size, back - 1, back + size, bottom, (long)bottom + size);
        if (bottom > SeaLevel && trees.Count == 0)
        {
            bool aboveTerrain = true;
            for (int x = 1; x <= size && aboveTerrain; x++)
            for (int z = 1; z <= size; z++)
                if (heights[x, z] >= bottom - 1) { aboveTerrain = false; break; }
            if (aboveTerrain) return blocks;
        }

        bool IsSolid(int x, int y, int z) => y <= HeightAt(x, z) ||
            (trees.TryGetValue((x, y, z), out var tree) && !IsLeaves(tree));
        bool IsSurface(int x, int y, int z) =>
            !IsSolid(x, y + 1, z) || !IsSolid(x - 1, y, z) || !IsSolid(x + 1, y, z) ||
            !IsSolid(x, y, z - 1) || !IsSolid(x, y, z + 1);

        for (int x = 0; x < size; x++)
        for (int z = 0; z < size; z++)
        {
            int worldX = chunkX * size + x;
            int worldZ = chunkZ * size + z;
            int height = HeightAt(worldX, worldZ);
            var biome = BiomeAt(worldX, worldZ);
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
                    Type = height < SeaLevel && worldY >= height - 1 ? Sand : TerrainBlock(biome, height, worldY),
                    Surface = (worldY == height || worldY >= lowestVisible) &&
                        IsSurface(worldX, worldY, worldZ)
                });
            }
            for (int worldY = Math.Max(bottom, height + 1);
                 worldY <= SeaLevel && worldY < bottom + size; worldY++)
                blocks.Add(new Block
                {
                    X = (byte)x, Y = (byte)(worldY - bottom), Z = (byte)z,
                    Type = Water, Surface = true, Opaque = false
                });
            int plantY = height + 1;
            if (height >= SeaLevel && plantY >= bottom && plantY < bottom + size &&
                biome is Biome.Plains or Biome.Forest &&
                (double)worldX * worldX + (double)worldZ * worldZ >= 9 &&
                !trees.ContainsKey((worldX, plantY, worldZ)))
            {
                uint hash = TreeHash(worldX + 1987, worldZ - 4171);
                uint chance = hash % 100;
                if (chance < (biome == Biome.Plains ? 24u : 14u))
                {
                    string plant = chance < 3 ? ((hash >> 8) % 3) switch
                    {
                        0 => "BaseMod.Client.DandelionBlock",
                        1 => "BaseMod.Client.PoppyBlock",
                        _ => "BaseMod.Client.CornflowerBlock"
                    } : "BaseMod.Client.ShortGrassBlock";
                    blocks.Add(new Block { X = (byte)x, Y = (byte)(plantY - bottom), Z = (byte)z,
                        Type = plant, Surface = true, Opaque = false, Health = 1 });
                }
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
                Type = type, Surface = IsLeaves(type) || IsSurface(x, y, z), Opaque = !IsLeaves(type)
            });
        }

        return blocks;
    }

    public override (int x, int y, int z) GetSpawnPosition() => (0, 1, 0);

    private static bool IsLeaves(string type) => type is Leaves or BirchLeaves or SpruceLeaves;

    private static Dictionary<(int x, int y, int z), string> TreeBlocks(
        int minX, int maxX, int minZ, int maxZ, int minY, long maxY)
    {
        var blocks = new Dictionary<(int, int, int), string>();
        for (int cellX = FloorDiv(minX - CrownRadius, TreeCellSize);
             cellX <= FloorDiv(maxX + CrownRadius, TreeCellSize); cellX++)
        for (int cellZ = FloorDiv(minZ - CrownRadius, TreeCellSize);
             cellZ <= FloorDiv(maxZ + CrownRadius, TreeCellSize); cellZ++)
        {
            uint hash = TreeHash(cellX, cellZ);
            // The inset guarantees that crowns in adjacent cells cannot overlap.
            int x = cellX * TreeCellSize + 2 + (int)((hash >> 3) % 6);
            int z = cellZ * TreeCellSize + 2 + (int)((hash >> 11) % 6);
            if ((double)x * x + (double)z * z < 12 * 12) continue;
            var biome = BiomeAt(x, z);
            if (biome == Biome.Desert || biome == Biome.Mountains ||
                hash % 6 >= (biome == Biome.Forest ? 4u : 2u)) continue;
            int ground = Height(x, z);
            if (ground < SeaLevel) continue;
            int trunkHeight = 4 + (int)((hash >> 19) & 1);
            var (log, leaves) = ((hash >> 23) % 3) switch
            {
                0 => (Log, Leaves),
                1 => (BirchLog, BirchLeaves),
                _ => (SpruceLog, SpruceLeaves)
            };
            if ((long)ground + trunkHeight + 1 < minY || (long)ground + 1 > maxY) continue;
            for (int y = ground + 1; y <= ground + trunkHeight; y++)
                blocks.Add((x, y, z), log);
            for (int dy = -2; dy <= 1; dy++)
            for (int dx = -CrownRadius; dx <= CrownRadius; dx++)
            for (int dz = -CrownRadius; dz <= CrownRadius; dz++)
            {
                int radius = dy == 1 || (log == SpruceLog && dy == 0) ? 1 : CrownRadius;
                if (Math.Abs(dx) > radius || Math.Abs(dz) > radius) continue;
                int leafX = x + dx, leafY = ground + trunkHeight + dy, leafZ = z + dz;
                if (leafY > SeaLevel && leafY > Height(leafX, leafZ))
                    blocks.TryAdd((leafX, leafY, leafZ), leaves);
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
        var (desert, mountain) = WorldBiome.Weights(x, z);
        double noise = WorldBiome.Perlin(x / 48.0, z / 48.0) * 10 + WorldBiome.Perlin(x / 19.0, z / 19.0) * 4;
        double highlands = mountain * (22 + WorldBiome.Perlin(x / 75.0, z / 75.0) * 13);
        double dunes = desert * WorldBiome.Perlin(x / 30.0, z / 30.0) * 3;
        return (int)Math.Round((noise + highlands + dunes) * spawnBlend);
    }

    private static Biome BiomeAt(int x, int z) => WorldBiome.At(x, z);

    private static string TerrainBlock(Biome biome, int height, int y)
    {
        if (biome == Biome.Desert)
            return y >= height - 3 ? Sand : y >= height - 7 ? Sandstone : Stone;
        if (biome == Biome.Mountains)
            return y == height && height >= 14 ? Snow :
                y >= height - 1 && height < 14 ? Gravel : Stone;
        return y == height ? Grass : y >= height - 3 ? Dirt : Stone;
    }

}