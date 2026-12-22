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

        // Captures terrain, vegetation, tree variants, block order and flags.
        const string expected = "C075BA7BC2167DF6933A3E1E0CFFB1B51A2D6BB87EF01FB33E4C189D3E858EAF";
        string actual = Fingerprint(new BaseWorldGen());
        if (actual != expected) throw new Exception($"Terrain changed: {expected} != {actual}");
    }
}
