namespace ModForge.Core.Network;

public class ChunkRequestData : NetworkData
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
}

public class ChunkData : NetworkData
{
    public string[] TypeSet { get; set; } = [];
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public byte Size { get; set; }
    public byte LodCellSize { get; set; } = 1;
    public BlockData[] Blocks { get; set; } = [];
}   