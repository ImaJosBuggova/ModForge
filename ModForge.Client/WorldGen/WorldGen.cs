using System;
using System.Collections.Generic;
using System.Numerics;
using ModForge.Client.Blocks;

namespace ModForge.Client.WorldGen;

public abstract class WorldGen
{
    public virtual void CreateSaveData(string saveDir) { }

    public virtual List<Block> GetChunkData(ModForge modForge, Vector3 chunkPosition)
    {
        throw new NotImplementedException();
    }
}