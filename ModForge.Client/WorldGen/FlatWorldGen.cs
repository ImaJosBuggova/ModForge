using System.Collections.Generic;
using System.Numerics;
using ModForge.Client.Blocks;

namespace ModForge.Client.WorldGen;

public class FlatWorldGen : WorldGen
{
    int chunkSize = 16;

    public override void CreateSaveData(string saveDir)
    {
        // TODO: Implement save data creation logic here
    }

    public override List<Block> GetChunkData(ModForge modForge, Vector3 chunkPosition)
    {
        var result = new List<Block>();

        for(int x = 0; x < chunkSize; x++)
        {
            for(int y = 0; y < chunkSize; y++)
            {
                for(int z = 0; z < chunkSize; z++)
                {
                    if (y <= 0)
                    {
                        result.Add(new BasicBlock(modForge));
                    }
                }
            }
        }

        return result;
    }
}