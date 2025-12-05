using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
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