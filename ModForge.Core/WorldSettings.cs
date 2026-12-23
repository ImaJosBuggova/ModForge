namespace ModForge.Core;

public static class WorldSettings
{
    public const int ChunkSize = 16;
    public const int ChunkRange = 1;
    public const int MinProtocolDistance = 2;
    /// <summary>Smallest render and update distance a player can choose; probes may lower it.</summary>
    public static int MinRenderDistance { get; set; } = 12;
    public const int MaxRenderDistance = 20;
    public const int VerticalChunkRange = 1;
}
