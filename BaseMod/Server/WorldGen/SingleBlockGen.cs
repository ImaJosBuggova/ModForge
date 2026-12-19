using ModForge.Server;
using ModForge.Server.Model;

namespace BaseMod.Server;

public class SingleBlockGen : WorldGen
{ 
    const int chunkSize = 16;

    public override void CreateSaveData(string saveDir)
    {
        // TODO: Implement save data creation logic here
    }

    public override List<Block> GetChunkBlocks(int chunkX, int chunkY, int chunkZ)
    {
        var result = new List<Block>();

        if(chunkX != 0 || chunkY != 0 || chunkZ != 0) return result;

        result.Add(new ()
        {
            X = 0,
            Y = 0,
            Z = 0,
            Type = "ModForge.Client.Blocks.BasicBlock",
            Surface = true
        });

        return result;
    }

    public override (int x, int y, int z) GetPlayerChunkPosition(int x, int y, int z)
    {
        return (x / chunkSize, y / chunkSize, z / chunkSize);
    }
}