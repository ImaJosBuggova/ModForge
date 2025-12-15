namespace ModForge.Server.Model;

public class Block
{
    public int Id { get; set; }

    public byte X { get; set; }

    public byte Y { get; set; }

    public byte Z { get; set; }

    public string Type { get; set; } = "";

    public bool Surface { get; set; }

    public bool Opaque { get; set; } = true;

    public virtual Chunk? Chunk { get; set; }
}