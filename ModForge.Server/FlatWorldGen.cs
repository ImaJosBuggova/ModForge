using System.Collections.Generic;
using System.Numerics;
using ModForge.Server.Model;

namespace ModForge.Server;

public class FlatWorldGen : WorldGen
{ 
    int chunkSize = 16;

    public override void CreateSaveData(string saveDir)
    {
        // TODO: Implement save data creation logic here
    }

    public override List<Block> GetChunkBlocks(int chunkX, int chunkY, int chunkZ)
    {
        var result = new List<Block>();

        if(chunkY != 0) return result;

        for (int x = 0; x < chunkSize; x++)
        {
            for (int z = 0; z < chunkSize; z++)
            {
                result.Add(new ()
                {
                    X = chunkX * chunkSize + x,
                    Y = 0,
                    Z = chunkZ * chunkSize + z,
                    Type = "ModForge.Client.Blocks.BasicBlock",
                    Surface = true
                });
            }
        }

        return result;
    }
}