using System.Security.Cryptography;
using System.Text;
using BaseMod.Server;
using ModForge.Server;

static class TerrainRegression
{
    public static void Run()
    {
        string Fingerprint(WorldGen generator)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var (x, z) in new[] { (0, 0), (-7, 9), (9, -7), (83, 73), (-100, -90) })
            for (int y = -3; y <= 7; y++)
            {
                hash.AppendData(Encoding.UTF8.GetBytes($"chunk:{x},{y},{z};"));
                foreach (var block in generator.GetChunkBlocks(x, y, z))
                    hash.AppendData(Encoding.UTF8.GetBytes(
                        $"{block.X},{block.Y},{block.Z},{block.Type},{block.Surface},{block.Opaque};"));
            }
            return Convert.ToHexString(hash.GetHashAndReset());
        }

        // Fingerprint captured from the pre-optimization generator, including block order and flags.
        const string expected = "592E30FBC984C46658FE81D05DFF99E342A72AC080E232D652C81CB8D8D5BEBC";
        string actual = Fingerprint(new BaseWorldGen());
        if (actual != expected) throw new Exception($"Terrain changed: {expected} != {actual}");
    }
}
