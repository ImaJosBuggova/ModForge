using System;

namespace ModForge.Client.App.World;

internal static class SkyLightField
{
    internal const int SectionSize = 8;
    internal const int MaxDistance = 8;
    internal const int MaxLight = MaxDistance + 1;
    private const int Width = SectionSize + MaxDistance * 2;
    private const byte Solid = byte.MaxValue;

    internal static byte[] Calculate((int x, int y, int z) section, Func<int, int, int, bool> opaque,
        Func<int, int, int, bool> exposed)
    {
        int volume = Width * Width * Width;
        var values = new byte[volume];
        var queue = new int[volume];
        int head = 0, tail = 0;
        int startX = section.x * SectionSize - MaxDistance;
        int startY = section.y * SectionSize - MaxDistance;
        int startZ = section.z * SectionSize - MaxDistance;
        static int Index(int x, int y, int z) => (y * Width + z) * Width + x;
        for (int y = 0; y < Width; y++)
        for (int z = 0; z < Width; z++)
        for (int x = 0; x < Width; x++)
        {
            int index = Index(x, y, z);
            int worldX = startX + x, worldY = startY + y, worldZ = startZ + z;
            if (opaque(worldX, worldY, worldZ)) values[index] = Solid;
            else if (exposed(worldX, worldY, worldZ))
            {
                values[index] = MaxLight;
                queue[tail++] = index;
            }
        }

        void Spread(int index, byte value)
        {
            if (values[index] != 0) return;
            values[index] = value;
            queue[tail++] = index;
        }
        while (head < tail)
        {
            int index = queue[head++];
            byte next = (byte)(values[index] - 1);
            if (next == 0) continue;
            int x = index % Width, z = index / Width % Width, y = index / (Width * Width);
            if (x > 0) Spread(index - 1, next);
            if (x + 1 < Width) Spread(index + 1, next);
            if (z > 0) Spread(index - Width, next);
            if (z + 1 < Width) Spread(index + Width, next);
            if (y > 0) Spread(index - Width * Width, next);
            if (y + 1 < Width) Spread(index + Width * Width, next);
        }
        var result = new byte[SectionSize * SectionSize * SectionSize];
        for (int y = 0; y < SectionSize; y++)
        for (int z = 0; z < SectionSize; z++)
        for (int x = 0; x < SectionSize; x++)
        {
            byte value = values[Index(x + MaxDistance, y + MaxDistance, z + MaxDistance)];
            result[(y * SectionSize + z) * SectionSize + x] = value == Solid ? (byte)0 : value;
        }
        return result;
    }
}
