using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Blocks;
using ModForge.Core.Network;
using ModForge.Client.App.Scenes;

namespace ModForge.Client.App.World;

public class Chunk : GameObject
{
    private const int BlocksPerUpdate = 256;
    //public List<Block> Blocks { get; private set; } = [];
    public OctreeNode Octree { get; private set; }

    private BlockData[] pendingBlocks;
    private Type[] blockTypes;
    private int nextBlock;
    private readonly Dictionary<(int x, int y, int z), Block> blocksByPosition = new();
    private readonly HashSet<(int x, int y, int z)> surfaceBlocks = new();
    private ChunkMesh mesh;
    private bool initialized;
    private bool lightingRegistered;
    internal byte LodCellSize { get; private set; } = 1;
    internal bool IsCoarseLod => LodCellSize > 1;
    private int transparentBlocks;
    private int shadowCasters;
    private readonly HashSet<Block> nonBatchedBlocks = new();
    private readonly Queue<BlockInteractionUpdate> pendingUpdates = new();
    public bool IsReady => nextBlock == pendingBlocks.Length;
    internal bool IsInitialized => initialized;
    internal bool HasBlocks => blocksByPosition.Count > 0;
    internal bool HasSurfaceBlocks => surfaceBlocks.Count > 0;
    internal bool HasTransparentBlocks => transparentBlocks > 0;
    internal bool HasShadowCasters => shadowCasters > 0;
    private bool inUpdateRange = true;
    private bool rangesSet;
    private bool inView = true;
    private bool simulationActive;
    private bool disposed;
    internal bool LocallyUpdating { get; private set; }
    internal bool InRenderRange { get; private set; } = true;
    internal void SetRanges(bool updating, bool rendering)
    {
        if (rangesSet && inUpdateRange == updating && InRenderRange == rendering) return;
        rangesSet = true;
        inUpdateRange = updating && !IsCoarseLod;
        InRenderRange = rendering;
        Visible = rendering;
        RefreshActivity();
    }

    internal void SetInView(bool value)
    {
        if (inView == value) return;
        inView = value;
        RefreshActivity();
    }

    private void RefreshActivity()
    {
        bool inRange = !IsCoarseLod && inUpdateRange && initialized && HasSurfaceBlocks;
        // Fluid activation scans every block, so head turns must not repeat it.
        bool activated = inRange && !simulationActive;
        simulationActive = inRange;
        bool updating = inRange && inView;
        LocallyUpdating = updating;
        SetChildrenChunkActivity(!updating, !InRenderRange);
        if (activated && Parent is GameScene scene) scene.ActivateChunkSimulation(this);
    }

    internal bool HasDrawableComponent => nonBatchedBlocks.Any(block => block.Visible);
    internal Block GetBlock((int x, int y, int z) position) => blocksByPosition.GetValueOrDefault(position);
    internal bool IsSurfaceBlock((int x, int y, int z) position) => surfaceBlocks.Contains(position);
    internal void InvalidateBoundary(int dx, int dy, int dz) => mesh?.InvalidateBoundary(dx, dy, dz);
    internal void InvalidatePosition((int x, int y, int z) position) => mesh?.InvalidatePosition(position);
    internal void InvalidateLighting() => mesh?.InvalidateLighting();
    internal void InvalidateLightingNear(Vector3 position) => mesh?.InvalidateLighting(position);
    internal IEnumerable<(int, int, int)> LightingSections => mesh?.LightingSections ?? [];
    internal void InvalidateLightingSection((int, int, int) section) => mesh?.InvalidateLightingSection(section);
    internal ChunkMesh Mesh => mesh;

    public Chunk(GameObject parent, byte[] data) : this(parent, Deserialize(data)) { }

    private static ChunkData Deserialize(byte[] data)
    {
        ChunkData chunkData = new();
        chunkData.Deserialize(data);
        return chunkData;
    }

    public Chunk(GameObject parent, ChunkData chunkData) : base(parent)
    {
        int chunkX = chunkData.X * 16;
        int chunkY = chunkData.Y * 16;
        int chunkZ = chunkData.Z * 16;
        
        Vector3 min = new(chunkX, chunkY, chunkZ);

        Octree = new OctreeNode(new BoundingBox(min, min + new Vector3(chunkData.Size)));

        LodCellSize = chunkData.LodCellSize is 1 or 2 or 4 or 8 or 16 ? chunkData.LodCellSize : (byte)1;
        blockTypes = chunkData.TypeSet.Select(ModLoader.ResolveBlockType).ToArray();
        pendingBlocks = chunkData.Blocks;
    }
    public override void Update(GameTime gameTime)
    {
        int loaded = 0;
        while (loaded < BlocksPerUpdate && nextBlock < pendingBlocks.Length)
        {
            var data = pendingBlocks[nextBlock++];
            var type = data.T < blockTypes.Length ? blockTypes[data.T] : ModLoader.FallbackBlockType;
            if (IsCoarseLod && !IsBatchedType(type)) type = ModLoader.FallbackBlockType;
            var block = (Block)Activator.CreateInstance(type, this);
            float centerOffset = (LodCellSize - 1) * 0.5f;
            block.Position = Octree.Bounds.Min + new Vector3(data.X + centerOffset, data.Y + centerOffset, data.Z + centerOffset);
            if (IsBatched(block))
            {
                AddLocal(block);
                TrackRenderType(block, 1);
            }
            else
            {
                Add(block);
                nonBatchedBlocks.Add(block);
            }
            blocksByPosition[Position(block)] = block;
            if (data.Surface) surfaceBlocks.Add(Position(block));
            if (!IsCoarseLod) Octree.Insert(block);
            loaded++;
        }
        if (!IsReady)
        {
            base.Update(gameTime);
            return;
        }
        pendingBlocks = [];
        blockTypes = [];
        nextBlock = 0;
        initialized = true;
        while (pendingUpdates.TryDequeue(out var update)) ApplyUpdateCore(update);
        RefreshActivity();
        if (Parent is GameScene scene) scene.ChunkContentsChanged(this);
        lightingRegistered = true;
        RebuildMesh();
        Enabled = false;
        base.Update(gameTime);
    }

    public void ApplyUpdate(BlockInteractionUpdate update)
    {
        if (IsCoarseLod) return;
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
        if (existing == null && update.Health <= 0) return false;
        bool surfaceChanged = update.Health > 0 && update.Surface
            ? surfaceBlocks.Add(key) : surfaceBlocks.Remove(key);
        if (existing != null && update.Health > 0 &&
            (existing.GetType().FullName == update.Type || existing.GetType() == ModLoader.ResolveBlockType(update.Type)))
        {
            existing.Health.Value = update.Health;
            if (surfaceChanged && initialized) RefreshActivity();
            return false;
        }
        bool meshChanged = false;
        Block added = null;
        Block addedBlock = null;
        if (existing != null)
        {
            meshChanged = IsBatched(existing);
            if (meshChanged) TrackRenderType(existing, -1);
            else nonBatchedBlocks.Remove(existing);
            Octree.Remove(existing);
            ClearChildren(existing);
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
            else
            {
                Add(block);
                nonBatchedBlocks.Add(block);
            }
            if (batched) TrackRenderType(block, 1);
            blocksByPosition[key] = block;
            Octree.Insert(block);
            addedBlock = block;
            meshChanged |= batched;
            if (batched) added = block;
        }
        if (meshChanged) mesh?.ApplyChange(existing != null && IsBatched(existing) ? existing : null, added);
        if (surfaceChanged && initialized) RefreshActivity();
        if (Parent is GameScene scene) scene.ChunkBlockChanged(this, key,
            lightingRegistered ? existing : null, lightingRegistered ? addedBlock : null);
        return meshChanged;
    }

    private static bool IsBatched(Block block) => IsBatchedType(block.GetType()) && block is IChunkBatchedBlock;

    private static bool IsBatchedType(Type type) =>
        typeof(IChunkBatchedBlock).IsAssignableFrom(type) && type.IsDefined(typeof(ChunkBatchedAttribute), false);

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
        // A removed chunk can still get the rest of this frame's Update; never give it new GPU buffers.
        if (disposed) return;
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
    internal void DrawTransparent(GameTime gameTime) { if (InRenderRange) mesh?.Draw(gameTime, true); }
    internal void DrawShadow(Effect effect, GameTime gameTime) { if (InRenderRange) mesh?.DrawShadow(effect, gameTime); }

    private static void ClearChildren(GameObject parent)
    {
        foreach (var child in parent) ClearChildren(child);
        parent.Clear();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            disposed = true;
            mesh?.Dispose();
            foreach (var child in this) ClearChildren(child);
            Clear();
        }
        base.Dispose(disposing);
    }
}