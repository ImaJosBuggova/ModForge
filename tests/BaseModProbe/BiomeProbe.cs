using System.Reflection;
using BaseMod.Client;
using BaseMod.Server;
using ModForge.Server;

static class BiomeProbe
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Run(BaseWorldGen generator, BlockRegistry registry)
    {
        Check(generator.GetSpawnPosition() == (0, 1, 0), "Spawn position changed");
        var spawn = generator.GetChunkBlocks(0, 0, 0);
        Check(spawn.Any(block => block.X == 0 && block.Y == 0 && block.Z == 0 &&
                block.Type == typeof(GrassBlock).FullName) &&
            !spawn.Any(block => block.X == 0 && block.Y == 1 && block.Z == 0),
            "Spawn must be clear above grass");
        foreach (var (id, type) in new[] {
            ("base:sand", typeof(SandBlock)), ("base:gravel", typeof(GravelBlock)),
            ("base:sandstone", typeof(SandstoneBlock)), ("base:snow", typeof(SnowBlock)) })
            Check(registry.TryGet(id, out var block) && block.BlockType == type.FullName,
                $"{id} must be registered");

        var biomeAt = typeof(BaseWorldGen).GetMethod("BiomeAt", BindingFlags.Static | BindingFlags.NonPublic)!;
        var counts = new Dictionary<(string biome, int quadrant), int>();
        var heights = new Dictionary<string, List<int>>();
        var columns = new Dictionary<string, int>();
        var trees = new Dictionary<string, int>();
        var examples = new Dictionary<string, (int x, int z)>();
        bool sandstone = false, snow = false, gravel = false, water = false;
        for (int ix = -4; ix <= 4; ix++)
        for (int iz = -4; iz <= 4; iz++)
        {
            if (ix == 0 || iz == 0) continue;
            int chunkX = ix * 48, chunkZ = iz * 48;
            var chunk = new Dictionary<(int x, int y, int z), string>();
            for (int chunkY = -1; chunkY <= 2; chunkY++)
                foreach (var block in generator.GetChunkBlocks(chunkX, chunkY, chunkZ))
                    Check(chunk.TryAdd((block.X, chunkY * 16 + block.Y, block.Z), block.Type),
                        "A biome chunk contains overlapping blocks");
            var terrainColumns = chunk.Where(pair => pair.Value == typeof(GrassBlock).FullName ||
                    pair.Value == typeof(DirtBlock).FullName || pair.Value == typeof(StoneBlock).FullName ||
                    pair.Value == typeof(SandBlock).FullName || pair.Value == typeof(SandstoneBlock).FullName ||
                    pair.Value == typeof(GravelBlock).FullName || pair.Value == typeof(SnowBlock).FullName)
                .GroupBy(pair => (pair.Key.x, pair.Key.z))
                .ToDictionary(group => group.Key, group => group.MaxBy(pair => pair.Key.y));
            for (int x = 0; x < 16; x++)
            for (int z = 0; z < 16; z++)
            {
                int worldX = chunkX * 16 + x, worldZ = chunkZ * 16 + z;
                string biome = biomeAt.Invoke(null, [worldX, worldZ])!.ToString()!;
                examples.TryAdd(biome, (chunkX, chunkZ));
                int quadrant = (ix > 0 ? 2 : 0) + (iz > 0 ? 1 : 0);
                counts[(biome, quadrant)] = counts.GetValueOrDefault((biome, quadrant)) + 1;
                columns[biome] = columns.GetValueOrDefault(biome) + 1;
                var terrain = terrainColumns[(x, z)];
                if (x > 0)
                    Check(Math.Abs(terrain.Key.y - terrainColumns[(x - 1, z)].Key.y) <= 3,
                        $"Abrupt terrain transition at ({worldX}, {worldZ})");
                if (z > 0)
                    Check(Math.Abs(terrain.Key.y - terrainColumns[(x, z - 1)].Key.y) <= 3,
                        $"Abrupt terrain transition at ({worldX}, {worldZ})");
                if (!heights.TryGetValue(biome, out var biomeHeights)) heights[biome] = biomeHeights = [];
                biomeHeights.Add(terrain.Key.y);
                string expected = terrain.Key.y < -3 ? typeof(SandBlock).FullName! : biome switch {
                    "Desert" => typeof(SandBlock).FullName!,
                    "Mountains" => terrain.Key.y >= 14 ? typeof(SnowBlock).FullName! : typeof(GravelBlock).FullName!,
                    _ => typeof(GrassBlock).FullName!
                };
                Check(terrain.Value == expected, $"Unexpected {biome} surface at ({worldX}, {worldZ})");
                if (terrain.Key.y < -3)
                {
                    water = true;
                    for (int y = terrain.Key.y + 1; y <= -3; y++)
                        Check(chunk.GetValueOrDefault((x, y, z)) == typeof(WaterBlock).FullName,
                            $"Missing water at ({worldX}, {y}, {worldZ})");
                }
                if (chunk.GetValueOrDefault((x, terrain.Key.y + 1, z)) is string trunk &&
                    (trunk == typeof(LogBlock).FullName || trunk == typeof(BirchLogBlock).FullName ||
                     trunk == typeof(SpruceLogBlock).FullName))
                {
                    Check(biome is "Plains" or "Forest", $"Tree on {biome} at ({worldX}, {worldZ})");
                    trees[biome] = trees.GetValueOrDefault(biome) + 1;
                }
                sandstone |= chunk.GetValueOrDefault((x, terrain.Key.y - 4, z)) == typeof(SandstoneBlock).FullName;
                snow |= terrain.Value == typeof(SnowBlock).FullName;
                gravel |= terrain.Value == typeof(GravelBlock).FullName;
            }
        }
        foreach (string biome in new[] { "Plains", "Forest", "Desert", "Mountains" })
        for (int quadrant = 0; quadrant < 4; quadrant++)
            Check(counts.GetValueOrDefault((biome, quadrant)) > 0,
                $"Missing {biome} in quadrant {quadrant} far from spawn");
        Check(heights["Mountains"].Average() > heights["Plains"].Average() + 8,
            "Mountains must be higher than plains");
        Check(sandstone && snow && gravel && water, "Expected biome materials and natural water");
        Check(trees.GetValueOrDefault("Forest") * (double)columns["Plains"] >
            trees.GetValueOrDefault("Plains") * (double)columns["Forest"],
            "Forests must have more trees than plains");
        foreach (var example in examples.Values)
            CheckBoundary(generator, example.x, example.z);
    }

    private static void CheckBoundary(BaseWorldGen generator, int chunkX, int chunkZ)
    {
        var first = generator.GetChunkBlocks(chunkX, 0, chunkZ);
        var repeat = new BaseWorldGen().GetChunkBlocks(chunkX, 0, chunkZ);
        Check(first.Select(block => (block.X, block.Y, block.Z, block.Type, block.Surface))
            .SequenceEqual(repeat.Select(block => (block.X, block.Y, block.Z, block.Type, block.Surface))),
            "Distant chunk generation is not deterministic");
        var blocks = new Dictionary<(int x, int y, int z), ModForge.Server.Model.Block>();
        for (int dx = 0; dx <= 1; dx++)
        for (int dz = 0; dz <= 1; dz++)
        for (int cy = -1; cy <= 2; cy++)
            foreach (var block in generator.GetChunkBlocks(chunkX + dx, cy, chunkZ + dz))
                Check(blocks.TryAdd((dx * 16 + block.X, cy * 16 + block.Y, dz * 16 + block.Z), block),
                    "Boundary chunks overlap");

        foreach (var (position, block) in blocks)
        {
            var (x, y, z) = position;
            if (!block.Opaque)
            {
                Check(block.Surface, "Transparent blocks must be included in snapshots");
                continue;
            }
            bool xSeam = (x is 15 or 16) && z >= 1 && z <= 14;
            bool zSeam = (z is 15 or 16) && x >= 1 && x <= 14;
            if ((!xSeam && !zSeam) || y >= 47) continue;
            bool Open((int, int, int) point) =>
                !blocks.TryGetValue(point, out var neighbor) || !neighbor.Opaque;
            bool exposed = Open((x, y + 1, z)) || Open((x - 1, y, z)) ||
                Open((x + 1, y, z)) || Open((x, y, z - 1)) || Open((x, y, z + 1));
            Check(block.Surface == exposed,
                $"Incorrect distant chunk boundary exposure at ({chunkX * 16 + x}, {y}, {chunkZ * 16 + z})");
        }
    }
}
