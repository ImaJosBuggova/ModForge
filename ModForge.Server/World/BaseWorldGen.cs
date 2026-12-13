using ModForge.Core;
using ModForge.Server.Model;

namespace ModForge.Server.World;

public class BaseWorldGen : WorldGen
{
    private const string Grass = "ModForge.Client.Mods.Base.GrassBlock";
    private const string Dirt = "ModForge.Client.Mods.Base.DirtBlock";
    private const string Stone = "ModForge.Client.Mods.Base.StoneBlock";

    public override List<Block> GetChunkBlocks(int chunkX, int chunkY, int chunkZ)
    {
        int size = WorldSettings.ChunkSize;
        int bottom = chunkY * size;
        var blocks = new List<Block>();

        for (int x = 0; x < size; x++)
        for (int z = 0; z < size; z++)
        {
            int worldX = chunkX * size + x;
            int worldZ = chunkZ * size + z;
            int height = Height(worldX, worldZ);
            int lowestVisible = Math.Min(Math.Min(Height(worldX - 1, worldZ), Height(worldX + 1, worldZ)),
                Math.Min(Height(worldX, worldZ - 1), Height(worldX, worldZ + 1))) + 1;

            for (int y = 0; y < size && bottom + y <= height; y++)
            {
                int worldY = bottom + y;
                blocks.Add(new Block
                {
                    X = (byte)x,
                    Y = (byte)y,
                    Z = (byte)z,
                    Type = worldY == height ? Grass : worldY >= height - 3 ? Dirt : Stone,
                    Surface = worldY == height || worldY >= lowestVisible
                });
            }
        }

        return blocks;
    }

    public override (int x, int y, int z) GetSpawnPosition() => (0, 1, 0);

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