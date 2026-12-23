using System.Xml.Schema;

namespace ModForge.Core.Network;

public class BlockData : NetworkData
{
    public byte X { get; set; }
    public byte Y { get; set; }
    public byte Z { get; set; }
    public byte T { get; set; }
    public bool Surface { get; set; } = true;

    
}