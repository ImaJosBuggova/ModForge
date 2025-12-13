namespace ModForge.Server.Model;

public class Block
{
    public int Id { get; set; }

    public int X { get; set; }

    public int Y { get; set; }

    public int Z { get; set; }

    public string Type { get; set; } = "";

    public bool Surface { get; set; }

    public bool Opaque { get; set; } = true;

    public virtual Chunk? Chunk { get; set; }
}