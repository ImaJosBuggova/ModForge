namespace ModForge.Core.Network;

public class ChunkData
{
    public string[] TypeDictionary { get; set; } = [];
    public byte X { get; set; }
    public byte Y { get; set; }
    public byte Z { get; set; }
    public BlockData[] Blocks { get; set; } = [];
}