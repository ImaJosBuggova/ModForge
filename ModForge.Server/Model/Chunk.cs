namespace ModForge.Server.Model;

public class Chunk
{
    public int Id { get; set; }

    public int X { get; set; }

    public int Y { get; set; }

    public int Z { get; set; }

    public virtual List<Block> Blocks { get; set; } = [];

    // public void SetSurfaceBlocks()
    // {
    //     foreach(var block in Blocks)
    //     {
    //         if(Blocks.Count(x =>
    //             (Math.Abs(x.X - block.X) == 1 && x.Y == block.Y && x.Z == block.Z) ||
    //             (Math.Abs(x.Y - block.Y) == 1 && x.X == block.X && x.Z == block.Z) ||
    //             (Math.Abs(x.Z - block.Z) == 1 && x.X == block.X && x.Y == block.Y)
    //         ) < 6) block.Surface = true;
    //     }
    // }
}

