using System.Collections.Generic;
using System.Numerics;

namespace ModForge.Server;

public class FlatWorldGen : WorldGen
{ 
    int chunkSize = 16;

    public override void CreateSaveData(string saveDir)
    {
        // TODO: Implement save data creation logic here
    }

    public override Dictionary<Vector3, string> GetChunkSurfaceBlocks(int chunkX, int chunkY, int chunkZ)
    {
        var blocks = new Dictionary<Vector3, string>();

        if(chunkY != 0) return blocks;

        for (int x = 0; x < chunkSize; x++)
        {
            for (int z = 0; z < chunkSize; z++)
            {
                blocks[new Vector3(chunkX * chunkSize + x, 0, chunkZ * chunkSize + z)] = "ModForge.Client.Blocks.BasicBlock";
            }
        }

        return blocks;
    }
}