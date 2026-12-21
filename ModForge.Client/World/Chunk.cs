using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Blocks;
using ModForge.Core.Network;
using ModForge.Client.Scenes;

namespace ModForge.Client.World;

public class Chunk : GameObject
{
    private const int BlocksPerUpdate = 256;
    //public List<Block> Blocks { get; private set; } = [];
    public OctreeNode Octree { get; private set; }

    private readonly ConcurrentQueue<Block> blockLoadQueue = new();
    private readonly Dictionary<(int x, int y, int z), Block> blocksByPosition = new();
    private ChunkMesh mesh;
    private bool initialized;
    private int transparentBlocks;
    private int shadowCasters;
    private readonly Queue<BlockInteractionUpdate> pendingUpdates = new();
    public bool IsReady => blockLoadQueue.IsEmpty;
    internal bool IsInitialized => initialized;
    internal bool HasTransparentBlocks => transparentBlocks > 0;
    internal bool HasShadowCasters => shadowCasters > 0;
    internal Block GetBlock((int x, int y, int z) position) => blocksByPosition.GetValueOrDefault(position);
    internal void InvalidateBoundary(int dx, int dy, int dz) => mesh?.InvalidateBoundary(dx, dy, dz);
    internal void InvalidatePosition((int x, int y, int z) position) => mesh?.InvalidatePosition(position);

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
        int loaded = 0;
        while (loaded < BlocksPerUpdate && blockLoadQueue.TryDequeue(out var block))
        {
            if (IsBatched(block))
            {
                AddLocal(block);
                TrackRenderType(block, 1);
            }
            else
                Add(block);
            blocksByPosition[Position(block)] = block;
            Octree.Insert(block);
            loaded++;
        }
        if (!blockLoadQueue.IsEmpty)
        {
            base.Update(gameTime);
            return;
        }
        initialized = true;
        while (pendingUpdates.TryDequeue(out var update)) ApplyUpdateCore(update);
        RebuildMesh();
        if (Parent is GameScene scene) scene.ChunkContentsChanged(this);
        Enabled = false;
        base.Update(gameTime);
    }

    public void ApplyUpdate(BlockInteractionUpdate update)
    {
        if (!initialized)
        {
            pendingUpdates.Enqueue(update);
            if (!Game.Components.Contains(this)) Game.Components.Add(this);
            return;
        }
        if (ApplyUpdateCore(update) && mesh == null) RebuildMesh();
    }

    private bool ApplyUpdateCore(BlockInteractionUpdate update)
    {
        var position = new Vector3(update.X, update.Y, update.Z);
        var key = ((int)position.X, (int)position.Y, (int)position.Z);
        blocksByPosition.TryGetValue(key, out var existing);
        if (existing != null && update.Health > 0 &&
            (existing.GetType().FullName == update.Type || existing.GetType() == ModLoader.ResolveBlockType(update.Type)))
        {
            existing.Health.Value = update.Health;
            return false;
        }
        bool meshChanged = false;
        Block added = null;
        if (existing != null)
        {
            meshChanged = IsBatched(existing);
            if (meshChanged) TrackRenderType(existing, -1);
            Octree.Remove(existing);
            Remove(existing);
            blocksByPosition.Remove(key);
        }
        if (update.Health > 0)
        {
            var type = ModLoader.ResolveBlockType(update.Type);
            var block = (Block)Activator.CreateInstance(type, this);
            block.Position = position;
            block.Health.Value = update.Health;
            bool batched = IsBatched(block);
            if (batched) AddLocal(block);
            else Add(block);
            if (batched) TrackRenderType(block, 1);
            blocksByPosition[key] = block;
            Octree.Insert(block);
            meshChanged |= batched;
            if (batched) added = block;
        }
        if (meshChanged) mesh?.ApplyChange(existing != null && IsBatched(existing) ? existing : null, added);
        if (Parent is GameScene scene) scene.ChunkBlockChanged(this, key);
        return meshChanged;
    }

    private static bool IsBatched(Block block) =>
        block is IChunkBatchedBlock && block.GetType().IsDefined(typeof(ChunkBatchedAttribute), false);

    private void TrackRenderType(Block block, int change)
    {
        int count;
        if (block.IsTransparent && !block.IsCutout)
            count = transparentBlocks += change;
        else
            count = shadowCasters += change;
        if ((change > 0 && count == 1) || (change < 0 && count == 0))
            (Parent as GameScene)?.UpdateChunkRenderTypes(this);
    }

    private void RebuildMesh()
    {
        mesh?.Dispose();
        mesh = this.OfType<Block>().Any(IsBatched) ? new ChunkMesh(this) : null;
        if (mesh != null && Parent is GameScene scene && scene.ContainsIndexedChunk(this) &&
            !Game.Components.Contains(this)) Game.Components.Add(this);
    }

    internal void RefreshTextureQuality()
    {
        if (initialized) RebuildMesh();
    }

    private static (int x, int y, int z) Position(Block block) =>
        ((int)block.Position.X, (int)block.Position.Y, (int)block.Position.Z);

    public override void Draw(GameTime gameTime) => mesh?.Draw(gameTime, false);
    internal void DrawTransparent(GameTime gameTime) => mesh?.Draw(gameTime, true);
    internal void DrawShadow(Effect effect, GameTime gameTime) => mesh?.DrawShadow(effect, gameTime);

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