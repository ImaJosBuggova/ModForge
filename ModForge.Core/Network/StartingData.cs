namespace ModForge.Core.Network;

public class StartingData : NetworkData
{
    public float PositionX { get; set; }
    public float PositionY { get; set; }
    public float PositionZ { get; set; }
    public float RotationX { get; set; }
    public float RotationY { get; set; }
    public ChunkData[] Chunks { get; set; } = [];
}