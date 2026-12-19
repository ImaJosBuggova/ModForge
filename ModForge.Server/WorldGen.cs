using Microsoft.EntityFrameworkCore.Query;
using ModForge.Server.Model;
using ModForge.Core.Network;

namespace ModForge.Server;

public abstract class WorldGen
{
    private readonly object chunkGenerationLock = new();

    public virtual void CreateSaveData(string saveDir) { }
    
    public virtual List<BlockData> GetChunkSurfaceBlocks(int chunkX, int chunkY, int chunkZ)
    {
        throw new NotImplementedException();
    }

    public virtual List<Block> GetChunkBlocks(int x, int y, int z)
    {
        throw new NotImplementedException();
    }

    public List<Block> GenerateChunkBlocks(int x, int y, int z)
    {
        lock (chunkGenerationLock)
            return GetChunkBlocks(x, y, z);
    }

    public virtual (int x, int y, int z) GetPlayerChunkPosition(int x, int y, int z)
    {
        throw new NotImplementedException();
    }

    public virtual (int x, int y, int z) GetSpawnPosition()
    {
        throw new NotImplementedException();
    }
}