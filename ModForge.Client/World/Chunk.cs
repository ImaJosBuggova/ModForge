using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using ModForge.Client.Blocks;
using ModForge.Core.Network;

namespace ModForge.Client.World;

public class Chunk : GameObject
{
    //public List<Block> Blocks { get; private set; } = [];
    public OctreeNode Octree { get; private set; }

    ConcurrentQueue<Block> blockLoadQueue = new();
    private ChunkMesh mesh;
    public bool IsReady => blockLoadQueue.IsEmpty;

    public Chunk(GameObject parent, byte[] data) : base(parent)
    {
        ChunkData chunkData = new();
        chunkData.Deserialize(data);

        int chunkX = chunkData.X * 16;
        int chunkY = chunkData.Y * 16;
        int chunkZ = chunkData.Z * 16;
        
        Vector3 min = new(chunkX, chunkY, chunkZ);

        Octree = new OctreeNode(new BoundingBox(min, min + new Vector3(chunkData.Size)));

        var types = chunkData.TypeSet.Select(ModLoader.ResolveBlockType).ToArray();

        foreach(var svrBlock in chunkData.Blocks)
        {
            var type = svrBlock.T < types.Length ? types[svrBlock.T] : ModLoader.FallbackBlockType;
            var block = (Block)Activator.CreateInstance(type, this);
            block.Position = new Vector3(chunkX + svrBlock.X, chunkY + svrBlock.Y, chunkZ + svrBlock.Z);
            //block.DrawOrder = 2;
            //block.Initialize();
            blockLoadQueue.Enqueue(block);
        }
    }
    public override void Update(GameTime gameTime)
    {
        while(blockLoadQueue.TryDequeue(out var block))
        {
            if (block is IChunkBatchedBlock && block.GetType().IsDefined(typeof(ChunkBatchedAttribute), false))
                AddLocal(block);
            else
                Add(block);
            Octree.Insert(block);
        }
        if (this.OfType<Block>().Any(block => block is IChunkBatchedBlock &&
            block.GetType().IsDefined(typeof(ChunkBatchedAttribute), false)))
            mesh = new ChunkMesh(this);
        Enabled = false;
        base.Update(gameTime);
    }

    public override void Draw(GameTime gameTime) => mesh?.Draw();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            mesh?.Dispose();
            Clear();
        }
        base.Dispose(disposing);
    }
}