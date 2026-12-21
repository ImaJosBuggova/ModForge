using System;

namespace BaseMod.Shared;

public enum Biome { Plains, Forest, Desert, Mountains }

public static class WorldBiome
{
    public static Biome At(int x, int z)
    {
        var (desert, mountain) = Weights(x, z);
        if (mountain >= 0.5) return Biome.Mountains;
        if (desert >= 0.5) return Biome.Desert;
        return Perlin(x / 180.0 + 81.2, z / 180.0 + 15.6) > 0 ? Biome.Forest : Biome.Plains;
    }

    public static (double desert, double mountain) Weights(int x, int z)
    {
        double distance = Math.Sqrt((double)x * x + (double)z * z);
        double awayFromSpawn = Fade(Math.Clamp((distance - 64) / 80, 0, 1));
        double dry = Perlin(x / 240.0 + 31.7, z / 240.0 - 19.3);
        double rugged = Perlin(x / 270.0 - 43.1, z / 270.0 + 27.8);
        double mountain = SmoothStep(0.08, 0.32, rugged) * awayFromSpawn;
        double desert = SmoothStep(0.08, 0.32, dry) * (1 - mountain) * awayFromSpawn;
        return (desert, mountain);
    }

    public static double Perlin(double x, double z)
    {
        int left = (int)Math.Floor(x);
        int back = (int)Math.Floor(z);
        double dx = x - left, dz = z - back;
        double u = Fade(dx), v = Fade(dz);
        double first = Lerp(Gradient(left, back, dx, dz), Gradient(left + 1, back, dx - 1, dz), u);
        double second = Lerp(Gradient(left, back + 1, dx, dz - 1), Gradient(left + 1, back + 1, dx - 1, dz - 1), u);
        return Lerp(first, second, v);
    }

    private static double Gradient(int x, int z, double dx, double dz)
    {
        uint hash = unchecked((uint)x * 0x8da6b343u + (uint)z * 0xd8163841u + 0xcb1ab31fu);
        hash ^= hash >> 13;
        hash *= 0x85ebca6bu;
        return (hash & 7) switch
        {
            0 => dx + dz, 1 => dx - dz, 2 => -dx + dz, 3 => -dx - dz,
            4 => dx, 5 => -dx, 6 => dz, _ => -dz
        };
    }

    private static double SmoothStep(double min, double max, double value) =>
        Fade(Math.Clamp((value - min) / (max - min), 0, 1));
    private static double Fade(double value) => value * value * value * (value * (value * 6 - 15) + 10);
    private static double Lerp(double first, double second, double amount) => first + (second - first) * amount;
}
