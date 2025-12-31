namespace ModForge.Core.Network;

public class ChunkRequestData : NetworkData
{
    public byte X { get; set; }
    public byte Y { get; set; }
    public byte Z { get; set; }
}

public class ChunkData : NetworkData
{
    public string[] TypeSet { get; set; } = [];
    public byte X { get; set; }
    public byte Y { get; set; }
    public byte Z { get; set; }
    public byte Size { get; set; }
    public BlockData[] Blocks { get; set; } = [];
}   