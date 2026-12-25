using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;
using ModForge.Core;

namespace ModForge.Client.App.World;

internal sealed class ClientLighting(GameScene scene)
{
    internal readonly record struct Sample(Color Illumination, Vector3 SourcePosition, Vector3 SourceColor,
        float SourceRadius, float SkyVisibility);
    private readonly Dictionary<(int x, int z), SortedSet<int>> columns = new();
    private readonly Dictionary<Block, (LightSource light, Vector3 linearColor)> sources = new();
    private readonly Dictionary<(int x, int y, int z), HashSet<Block>> sourceChunks = new();
    // Concurrent because mesh workers sample light in parallel; everything else is only read by them.
    private readonly ConcurrentDictionary<(int x, int y, int z), byte[]> skySections = new();

    public void TrimSky((int x, int y, int z) center, int radius)
    {
        int sectionsPerChunk = WorldSettings.ChunkSize / SkyLightField.SectionSize;
        int keep = radius + 1;
        foreach (var section in new List<(int x, int y, int z)>(skySections.Keys))
        {
            int x = (int)Math.Floor((double)section.x / sectionsPerChunk);
            int y = (int)Math.Floor((double)section.y / sectionsPerChunk);
            int z = (int)Math.Floor((double)section.z / sectionsPerChunk);
            if (Math.Abs((long)x - center.x) > keep || Math.Abs((long)y - center.y) > keep ||
                Math.Abs((long)z - center.z) > keep)
                skySections.TryRemove(section, out _);
        }
    }

    public void InvalidateSky((int x, int y, int z) chunk)
    {
        int sectionsPerChunk = WorldSettings.ChunkSize / SkyLightField.SectionSize;
        int reach = SkyLightField.MaxDistance / SkyLightField.SectionSize;
        int minX = chunk.x * sectionsPerChunk - reach;
        int maxX = (chunk.x + 1) * sectionsPerChunk - 1 + reach;
        int minZ = chunk.z * sectionsPerChunk - reach;
        int maxZ = (chunk.z + 1) * sectionsPerChunk - 1 + reach;
        int maxY = (chunk.y + 1) * sectionsPerChunk - 1 + reach;
        foreach (var key in new List<(int x, int y, int z)>(skySections.Keys))
            if (key.x >= minX && key.x <= maxX && key.z >= minZ && key.z <= maxZ && key.y <= maxY)
                skySections.TryRemove(key, out _);
    }

    public void Add(Block block)
    {
        var position = block.Position;
        if (!block.IsTransparent)
        {
            var key = ((int)position.X, (int)position.Z);
            if (!columns.TryGetValue(key, out var heights)) columns[key] = heights = new();
            heights.Add((int)position.Y);
        }
        if (block.Light is { } light)
        {
            if (!float.IsFinite(light.Radius) || light.Radius <= 0 || light.Radius > 16 ||
                !float.IsFinite(light.Intensity) || light.Intensity < 0 ||
                !float.IsFinite(light.Offset.X) || !float.IsFinite(light.Offset.Y) || !float.IsFinite(light.Offset.Z))
                throw new InvalidOperationException($"Invalid light source on {block.GetType().FullName}.");
            var color = light.Color.ToVector3();
            var linearColor = new Vector3(MathF.Pow(color.X, 2.2f), MathF.Pow(color.Y, 2.2f),
                MathF.Pow(color.Z, 2.2f));
            sources.Add(block, (light, linearColor));
            var chunk = SourceChunk(block.Position + light.Offset);
            if (!sourceChunks.TryGetValue(chunk, out var blocks)) sourceChunks[chunk] = blocks = new();
            blocks.Add(block);
        }
    }

    public void Remove(Block block)
    {
        if (!block.IsTransparent)
        {
            var key = ((int)block.Position.X, (int)block.Position.Z);
            if (columns.TryGetValue(key, out var heights))
            {
                heights.Remove((int)block.Position.Y);
                if (heights.Count == 0) columns.Remove(key);
            }
        }
        if (sources.Remove(block, out var source))
        {
            var chunk = SourceChunk(block.Position + source.light.Offset);
            if (sourceChunks.TryGetValue(chunk, out var blocks))
            {
                blocks.Remove(block);
                if (blocks.Count == 0) sourceChunks.Remove(chunk);
            }
        }
    }

    public Color Illuminate(Color tint, Vector3 position, float daylight) =>
        IlluminateSample(tint, position, daylight).Illumination;

    internal Sample IlluminateSample(Color tint, Vector3 position, float daylight)
    {
        int xPosition = (int)MathF.Floor(position.X + 0.5f);
        int yPosition = (int)MathF.Floor(position.Y + 0.5f);
        int zPosition = (int)MathF.Floor(position.Z + 0.5f);
        float skyVisibility = (float)SkyLight(xPosition, yPosition, zPosition) / SkyLightField.MaxLight;
        float sky = daylight * skyVisibility;
        var illumination = new Vector3(Math.Max(0.04f, sky));
        Vector3 sourcePosition = Vector3.Zero, sourceColor = Vector3.Zero;
        float brightest = 0f, sourceRadius = 0f;
        if (sources.Count == 0)
            return new(new Color(tint.ToVector3() * illumination) { A = tint.A },
                sourcePosition, sourceColor, sourceRadius, skyVisibility);
        var chunk = SourceChunk(position);
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
        for (int z = -1; z <= 1; z++)
        {
            if (!sourceChunks.TryGetValue((chunk.x + x, chunk.y + y, chunk.z + z), out var blocks)) continue;
            foreach (var block in blocks)
            {
                var (light, linearColor) = sources[block];
                var origin = block.Position + light.Offset;
                float distance = Vector3.Distance(origin, position);
                if (distance >= light.Radius || !Visible(origin, position)) continue;
                float strength = light.Intensity * (1f - distance / light.Radius);
                var contribution = light.Color.ToVector3() * strength;
                illumination = Vector3.Max(illumination, contribution);
                float brightness = Math.Max(contribution.X, Math.Max(contribution.Y, contribution.Z));
                if (brightness > brightest)
                {
                    brightest = brightness;
                    sourcePosition = origin;
                    sourceColor = linearColor * light.Intensity;
                    sourceRadius = light.Radius;
                }
            }
        }
        illumination = Vector3.Clamp(illumination, Vector3.Zero, Vector3.One);
        return new(new Color(tint.ToVector3() * illumination) { A = tint.A },
            sourcePosition, sourceColor, sourceRadius, skyVisibility);
    }

    private byte SkyLight(int x, int y, int z)
    {
        if (IsOpaque(x, y, z)) return 0;
        if (IsExposed(x, y, z)) return SkyLightField.MaxLight;
        const int size = SkyLightField.SectionSize;
        var section = ((int)Math.Floor((double)x / size), (int)Math.Floor((double)y / size),
            (int)Math.Floor((double)z / size));
        if (!skySections.TryGetValue(section, out var values))
            skySections[section] = values = SkyLightField.Calculate(section, IsOpaque, IsExposed);
        int localX = x - section.Item1 * size, localY = y - section.Item2 * size, localZ = z - section.Item3 * size;
        return values[(localY * size + localZ) * size + localX];
    }

    private bool IsOpaque(int x, int y, int z) =>
        columns.TryGetValue((x, z), out var heights) && heights.Contains(y);

    private bool IsExposed(int x, int y, int z) =>
        !columns.TryGetValue((x, z), out var heights) || heights.Max <= y;

    private static (int x, int y, int z) SourceChunk(Vector3 position) =>
        ((int)MathF.Floor(position.X / WorldSettings.ChunkSize),
         (int)MathF.Floor(position.Y / WorldSettings.ChunkSize),
         (int)MathF.Floor(position.Z / WorldSettings.ChunkSize));

    private bool Visible(Vector3 from, Vector3 to)
    {
        int steps = (int)MathF.Ceiling(Vector3.Distance(from, to) * 2);
        for (int i = 1; i < steps; i++)
        {
            var point = Vector3.Lerp(from, to, (float)i / steps);
            var block = scene.GetChunkBlock(((int)MathF.Floor(point.X + 0.5f),
                (int)MathF.Floor(point.Y + 0.5f), (int)MathF.Floor(point.Z + 0.5f)));
            if (block != null && !block.IsTransparent) return false;
        }
        return true;
    }
}
