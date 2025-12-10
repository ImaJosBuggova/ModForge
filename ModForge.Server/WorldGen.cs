using System;
using System.Collections.Generic;
using System.Numerics;

namespace ModForge.Server;

public abstract class WorldGen
{
    public virtual void CreateSaveData(string saveDir) { }
    
    public virtual List<BlockData> GetChunkSurfaceBlocks(int chunkX, int chunkY, int chunkZ)
    {
        throw new NotImplementedException();
    }

    public virtual List<BlockData> GetBlocks(int playerX, int playerY, int playerZ)
    {
        throw new NotImplementedException();
    }
}