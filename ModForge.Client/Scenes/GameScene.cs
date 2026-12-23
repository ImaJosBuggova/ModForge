using System;
using System.Collections.Generic;
using System.Buffers.Binary;
using System.Linq;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.GUI;
using PlayerEntity = ModForge.Client.Entities.Player;
using ModForge.Client.Entities;
using ModForge.Client.Rendering;
using ModForge.Client.World;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Client.Scenes;

public partial class GameScene(ModForge modForge, bool loadInitialChunks = false) : Scene(modForge)
{
    public PlayerEntity Player { get; private set; }
    public PlayerHUD PlayerHUD { get; private set; }
    internal DebugOverlay DebugOverlay { get; private set; }
    public InputManager InputManager { get; private set; } = new InputManager(modForge);
    private GameMenu gameMenu;
    public GameChat Chat { get; private set; }
    public InventoryController Inventory { get; private set; }
    public SleepingPlayerManager SleepingPlayers { get; private set; }
    private SkyRenderer skyRenderer;
    internal SunShadowRenderer SunShadows { get; private set; }
    private FirstPersonHand hand;
    public ItemRenderer ItemRenderer { get; private set; }
    public ParticleSystem Particles { get; private set; }
    private ArrowEffects arrowEffects;
    private int nextShotId;
    public BlockInteractionController.BlockPredictions BlockPredictions { get; private set; }
    private FluidPrediction fluidPrediction;
    private ClientLighting lighting;
    private readonly IncomingPackets incomingPackets = new();
    public PlayerVisualFeedback VisualFeedback { get; } = new();
    public EntityManager Entities { get; private set; }
    public ItemDropTracker ItemDrops { get; } = new();
    private int sentRenderDistance;
    public WorldTimeTracker WorldTime { get; } = new();
    public BoundingFrustum ViewFrustum { get; } = new(Matrix.Identity);
    public BasicEffect ChunkEffect { get; private set; }
    public AlphaTestEffect CutoutEffect { get; private set; }
    public WeatherTracker Weather { get; } = new();
    public WeatherRenderer WeatherRenderer { get; private set; }
    public float WorldLight => MathHelper.Lerp(0.18f, 1f, SkyRenderer.Daylight((float)WorldTime.NormalizedTime));
    public bool IsMenuOpen => gameMenu?.IsOpen ?? false;
    public bool IsLoading { get; private set; } = loadInitialChunks;
    public bool IsPaused => IsLoading || (gameMenu?.BlocksGameplay ?? false) || (Chat?.BlocksGameplay ?? false) ||
        (Inventory?.BlocksGameplay ?? false);
    private readonly Dictionary<int, RemotePlayer> players = new();
    private readonly Dictionary<(int x, int y, int z), Chunk> chunks = new();
    private readonly HashSet<(int x, int y, int z)> requestedChunks = new();
    private readonly HashSet<(int x, int y, int z)> loadedChunks = new();
    private readonly Queue<(int x, int y, int z)> textureRefreshChunks = new();
    private readonly Queue<((int x, int y, int z) chunk, (int, int, int) section)> daylightRefresh = new();
    private readonly HashSet<((int x, int y, int z) chunk, (int, int, int) section)> daylightPending = new();
    private readonly Queue<Chunk> dirtyMeshes = new();
    private readonly Queue<Chunk> priorityMeshes = new();
    private readonly Queue<Chunk> changedMeshes = new();
    private readonly HashSet<Chunk> queuedMeshes = new();
    private readonly HashSet<Chunk> queuedPriorityMeshes = new();
    private readonly HashSet<Chunk> queuedChangedMeshes = new();
    private double chunkClock;
    private double areaLastProgress;
    private int areaRequestId;
    private bool areaRequestPending;
    private bool areaNeedsRequest;
    private bool initialAreaRequested;
    private double miningTimer;
    private int currentRenderDistance;
    private (int x, int y, int z)? currentChunk;
    private (int x, int y, int z)? lightCenter;
    private int lightRadius;
    public bool HasInitialState { get; private set; }
    public int ServerTicksPerSecond { get; private set; } = ServerTickProtocol.MaxTicksPerSecond;

    public override void Initialize()
    {
        base.Initialize();
        DrawOrder = -100;
        skyRenderer = new SkyRenderer(GraphicsDevice);
        SunShadows = new SunShadowRenderer(GraphicsDevice);
        GameSettings.TextureQualityChanged += OnTextureQualityChanged;
        GameSettings.AmbientOcclusionChanged += OnAmbientOcclusionChanged;
        ChunkEffect = new BasicEffect(GraphicsDevice) { TextureEnabled = true, VertexColorEnabled = true, LightingEnabled = false };
        CutoutEffect = new AlphaTestEffect(GraphicsDevice) { VertexColorEnabled = true, AlphaFunction = CompareFunction.Greater, ReferenceAlpha = 128 };
        Player = new PlayerEntity(this) { Position = new Vector3(0, 1, 0) };
        ItemRenderer = new ItemRenderer(this);
        ItemRenderer.WarmIcons();
        Inventory = new InventoryController(this);
        BlockPredictions = new BlockInteractionController.BlockPredictions(this);
        lighting = new ClientLighting(this);
        Particles = new ParticleSystem(this) { DrawOrder = 1 };
        Add(Particles);
        fluidPrediction = new FluidPrediction(this);
        Add(Inventory);
        SleepingPlayers = new SleepingPlayerManager(this) { RequestInspect = Inventory.RequestInspect };
        Entities = new EntityManager(this);
        var itemDropRenderer = new ItemDropRenderer(this, ItemDrops);
        Add(itemDropRenderer);
        SunShadows.DrawExtra = itemDropRenderer.DrawShadow;
        PlayerHUD = new PlayerHUD(this) { DrawOrder = 3, UpdateOrder = -5 };
        InputManager.UpdateOrder = -20;
        Game.Components.Add(InputManager);
        Add(Player);
        Game.Components.Add(PlayerHUD);
        DebugOverlay = new DebugOverlay(this) { DrawOrder = 4 };
        Game.Components.Add(DebugOverlay);
        Add(new TransparentChunkRenderer(this));
        WeatherRenderer = new WeatherRenderer(this, Camera, Weather);
        ModLoader.RegisterWeatherEffects(WeatherRenderer);
        Add(WeatherRenderer);
        hand = new FirstPersonHand(this) { DrawOrder = 2 };
        Game.Components.Add(hand);
        Game.Components.Add(new BlockDamageRenderer(this) { DrawOrder = 1 });
        arrowEffects = new ArrowEffects(this) { DrawOrder = 1 };
        Game.Components.Add(arrowEffects);
        Chat = new GameChat(this);
        Game.Components.Add(Chat);
        gameMenu = new GameMenu(this, true);
        Add(gameMenu);
        if (IsLoading) Add(new WorldLoadingOverlay(this));
        Game.IsMouseVisible = IsLoading;
        Game.LockMouse = !IsLoading;
    }

    public override void Update(GameTime gameTime)
    {
        if (!ReferenceEquals(Game.Scene, this)) return;
        WorldTime.Update(gameTime.ElapsedGameTime.TotalSeconds);
        for (int examined = 0, refreshed = 0;
             examined < 64 && refreshed < 2 && daylightRefresh.TryDequeue(out var pending); examined++)
        {
            daylightPending.Remove(pending);
            if (!chunks.TryGetValue(pending.chunk, out var chunk)) continue;
            chunk.InvalidateLightingSection(pending.section);
            refreshed++;
        }
        VisualFeedback.Update((float)gameTime.ElapsedGameTime.TotalSeconds);
        BlockPredictions.Update(gameTime.ElapsedGameTime.TotalSeconds);
        fluidPrediction.Update(gameTime.ElapsedGameTime.TotalSeconds);
        while (incomingPackets.TryReceive(out var packet, out var decodedChunks))
        {
            if (packet.Code == ServerTickProtocol.Code && packet.Data.Length == ServerTickProtocol.PayloadSize)
            {
                if (ServerTickProtocol.TryRead(packet.Data, out int ticksPerSecond))
                    ServerTicksPerSecond = ticksPerSecond;
                else
                    Console.Error.WriteLine("Invalid server tick-rate packet.");
                continue;
            }
            if (DebugOverlay.Process(packet)) continue;
            if (WorldTime.Process(packet)) continue;
            if (Weather.Process(packet)) continue;
            if (arrowEffects.Process(packet)) continue;
            if (VisualFeedback.Process(packet, players) || Entities.Process(packet) || ItemDrops.Process(packet)) continue;
            if (Inventory.Process(packet) || SleepingPlayers.Process(packet)) continue;
            if (BlockPredictions.Process(packet)) continue;
            if (BlockInteractionController.Process(packet, BlockPredictions.ApplyServer)) continue;
            if (packet.Code == ChatProtocol.ServerMessage)
                Chat.AddMessage(System.Text.Encoding.UTF8.GetString(packet.Data));
            else if (packet.Code == 1)
            {
                AcceptChunk(decodedChunks[0], gameTime);
            }
            else if (packet.Code == ChunkBatchProtocol.ResponseCode)
            {
                foreach (var data in decodedChunks) AcceptChunk(data, gameTime);
            }
            else if (packet.Code == ChunkBatchProtocol.EmptyChunksCode)
            {
                if (!ChunkBatchProtocol.TryReadEmptyChunks(packet.Data, out var emptyChunks))
                {
                    Console.Error.WriteLine("Invalid empty chunk response.");
                    continue;
                }
                foreach (var key in emptyChunks) AcceptEmptyChunk(key);
            }
            else if (packet.Code == ChunkBatchProtocol.AreaCode && packet.Data.Length == sizeof(int))
            {
                if (BinaryPrimitives.ReadInt32LittleEndian(packet.Data) == areaRequestId)
                {
                    areaRequestPending = false;
                    areaNeedsRequest = requestedChunks.Any(key => !loadedChunks.Contains(key));
                    areaLastProgress = chunkClock;
                }
            }
            else if (packet.Code == ChunkBatchProtocol.AreaProgressCode && packet.Data.Length == sizeof(int) &&
                     areaRequestPending && BinaryPrimitives.ReadInt32LittleEndian(packet.Data) == areaRequestId)
                areaLastProgress = chunkClock;
            else if (packet.Code == 2)
            {
                var state = packet.AsType<PlayerStateData>();
                if (players.TryGetValue(state.Id, out var remote)) remote.Apply(state);
                else
                {
                    remote = new RemotePlayer(this, state);
                    players.Add(state.Id, remote);
                    Add(remote);
                }
            }
            else if (packet.Code == 3)
            {
                var id = packet.AsType<PlayerIdData>().Id;
                if (players.Remove(id, out var remote)) Remove(remote);
            }
            else if (packet.Code == 4)
            {
                var health = packet.AsType<PlayerHealthData>();
                Player.Stats.Get<int>("MaxHealth").Value = health.MaxHealth;
                Player.Stats.Get<int>("Health").Value = health.Health;
                Game.IsMouseVisible = IsLoading || Player.IsDead || gameMenu.IsOpen || Inventory.IsOpen;
                Game.LockMouse = !Game.IsMouseVisible;
            }
            else if (packet.Code == 5)
            {
                var transform = packet.AsType<PlayerTransformData>();
                Player.Position = new Vector3(transform.PositionX, transform.PositionY, transform.PositionZ);
                Player.Physics.Reset();
                Player.ResetPhysicsTimeline();
                Camera.Rotation = new Quaternion(transform.RotationX, transform.RotationY, 0, 0);
                Player.NetworkSync.Reset(Player.Position, Camera.Rotation);
                currentChunk = null;
                HasInitialState = true;
            }
            else if (packet.Code == 6)
            {
                var correction = packet.AsType<MovementCorrectionData>();
                Player.Position = new Vector3(correction.Transform.PositionX, correction.Transform.PositionY, correction.Transform.PositionZ);
                Player.Physics.Reset();
                Player.ResetPhysicsTimeline();
                Camera.Rotation = new Quaternion(correction.Transform.RotationX, correction.Transform.RotationY, 0, 0);
                Player.NetworkSync.Reset(Player.Position, Camera.Rotation);
                Client.TrySend(new(6, new PlayerIdData { Id = correction.Id }.Serialize()));
                Console.WriteLine("Server corrected invalid movement.");
            }
        }

        for (int i = 0; i < 2 && textureRefreshChunks.TryDequeue(out var key); i++)
            if (chunks.TryGetValue(key, out var chunk)) chunk.RefreshTextureQuality();

        SleepingPlayers.Update();
        if (!HasInitialState || Player.IsDead) return;
        int renderDistance = Math.Clamp(GameSettings.Current.RenderDistance, WorldSettings.MinRenderDistance, WorldSettings.MaxRenderDistance);
        if (sentRenderDistance != renderDistance && Client.TrySend(new(15, [(byte)renderDistance])))
            sentRenderDistance = renderDistance;
        VisualFeedback.UpdateSelectedSlot(PlayerHUD.SelectedSlot);
        UpdateChunks(gameTime.ElapsedGameTime.TotalSeconds);
        if (IsLoading && InitialChunksReady == InitialChunkCount)
        {
            IsLoading = false;
            Game.IsMouseVisible = false;
            Game.LockMouse = true;
        }
        if (!IsPaused && Game.IsActive && Inventory.Own != null)
        {
            bool hit = InputManager.IsJustPressed("Hit");
            HandleCombatInput(hit, InputManager.IsJustPressed("Use"));
            if (hit || !InputManager.IsPressed("Hit")) miningTimer = 0;
            else if (Inventory.Own.Slots[PlayerHUD.SelectedSlot]?.ItemId != CombatProtocol.Bow)
            {
                miningTimer += Math.Max(0, gameTime.ElapsedGameTime.TotalSeconds);
                if (miningTimer >= 0.2)
                {
                    miningTimer = 0;
                    if (BlockInteractionController.HandleInput(this, true, false, TargetPlayer(CombatProtocol.MeleeRange) != null))
                        hand.Swing();
                }
            }
        }
        else miningTimer = 0;
    }

    private void OnTextureQualityChanged(TextureQualityLevel quality)
    {
        ItemRenderer?.RefreshTextureQuality();
        QueueMeshRefresh();
    }

    private void OnAmbientOcclusionChanged() => QueueMeshRefresh();

    private void QueueMeshRefresh()
    {
        textureRefreshChunks.Clear();
        foreach (var key in chunks.Keys) textureRefreshChunks.Enqueue(key);
    }

    private void AcceptChunk(ChunkData data, GameTime gameTime)
    {
        var key = (data.X, data.Y, data.Z);
        if (data.Blocks.Length == 0)
        {
            AcceptEmptyChunk(key);
            return;
        }
        areaLastProgress = chunkClock;
        if (requestedChunks.Contains(key) && !loadedChunks.Contains(key))
        {
            var chunk = new Chunk(this, data);
            chunks.Add(key, chunk);
            Add(chunk);
            loadedChunks.Add(key);
        }
        else if (!requestedChunks.Contains(key))
            Client.TrySend(new(BlockInteractionProtocol.UnloadCode, new ChunkRequestData { X = key.X, Y = key.Y, Z = key.Z }.Serialize()));
    }

    private void AcceptEmptyChunk((int x, int y, int z) key)
    {
        areaLastProgress = chunkClock;
        if (requestedChunks.Contains(key)) loadedChunks.Add(key);
        else Client.TrySend(new(BlockInteractionProtocol.UnloadCode,
            new ChunkRequestData { X = key.x, Y = key.y, Z = key.z }.Serialize()));
    }

    internal void HandleCombatInput(bool hit, bool use)
    {
        if ((hit || use) && Inventory.Own != null)
        {
            int slot = PlayerHUD.SelectedSlot;
            var held = Inventory.Own.Slots[slot];
            bool bow = held?.ItemId == CombatProtocol.Bow;
            var aimedPlayer = TargetPlayer(bow && hit ? CombatProtocol.BowRange : CombatProtocol.MeleeRange);
            if (BlockInteractionController.HandleInput(this, hit && !bow, use, aimedPlayer != null))
            {
                if (hit && !bow) hand.Swing();
                return;
            }
            if (hit)
            {
                if (!bow) hand.Swing();
                if (bow && !Inventory.Own.Slots.Any(item => item?.ItemId == CombatProtocol.Arrow))
                    Chat.AddMessage("No arrows.");
                else
                {
                    var target = aimedPlayer;
                    if (target != null || bow)
                    {
                        Player.NetworkSync.SendTransform(Player.Position, Camera.Rotation);
                        if (bow)
                        {
                            int id = nextShotId = nextShotId == int.MaxValue ? 1 : nextShotId + 1;
                            byte[] request = new byte[10];
                            CombatProtocol.Request(CombatProtocol.Shoot, (byte)slot, target?.Id ?? 0).CopyTo(request, 0);
                            BinaryPrimitives.WriteInt32LittleEndian(request.AsSpan(6), id);
                            if (Client.TrySend(new(CombatProtocol.PredictedShotCode, request)))
                                arrowEffects.Predict(id, Camera.Position, Camera.Forward, target?.Id ?? 0);
                        }
                        else Client.TrySend(new(CombatProtocol.RequestCode,
                            CombatProtocol.Request(CombatProtocol.Melee, (byte)slot, target?.Id ?? 0)));
                    }
                }
            }
            else if (held == null && use)
            {
                var target = aimedPlayer;
                if (target != null)
                {
                    Player.NetworkSync.SendTransform(Player.Position, Camera.Rotation);
                    Client.TrySend(new(CombatProtocol.RequestCode, CombatProtocol.Request(CombatProtocol.Heal, (byte)slot, target.Id)));
                }
            }
        }
    }

    internal bool TryGetRemotePlayer(int id, out RemotePlayer player) => players.TryGetValue(id, out player);

    internal void ApplyBlockUpdate(BlockInteractionUpdate update)
    {
        var key = ChunkPosition(new Vector3(update.X, update.Y, update.Z));
        if (!chunks.TryGetValue(key, out var chunk))
        {
            if (update.Health <= 0 || !loadedChunks.Contains(key)) return;
            chunk = new Chunk(this, new ChunkData
                { X = key.x, Y = key.y, Z = key.z, Size = WorldSettings.ChunkSize });
            chunks.Add(key, chunk);
            AddLocal(chunk);
            chunk.Update(new GameTime());
        }
        chunk.ApplyUpdate(update);
        fluidPrediction?.Changed((update.X, update.Y, update.Z));
    }

    internal void ConfirmFluidUpdate(BlockInteractionUpdate update) => fluidPrediction?.Confirm(update);

    internal global::ModForge.Client.Blocks.Block GetChunkBlock((int x, int y, int z) position)
    {
        var key = ChunkPosition(new Vector3(position.x, position.y, position.z));
        return chunks.TryGetValue(key, out var chunk) && chunk.IsInitialized ? chunk.GetBlock(position) : null;
    }

    internal bool IsChunkInitialized((int x, int y, int z) position)
    {
        var key = ChunkPosition(new Vector3(position.x, position.y, position.z));
        return chunks.TryGetValue(key, out var chunk) ? chunk.IsInitialized : loadedChunks.Contains(key);
    }

    internal Color LightAt(Color tint, Vector3 position) =>
        LightSampleAt(tint, position).Illumination;

    internal ClientLighting.Sample LightSampleAt(Color tint, Vector3 position) =>
        lighting == null ? new(tint, Vector3.Zero, Vector3.Zero, 0f, 1f) :
        lighting.IlluminateSample(tint, position, WorldLight);

    internal ClientLighting.Sample MeshLightSampleAt(Vector3 position) =>
        lighting == null ? new(Color.White, Vector3.Zero, Vector3.Zero, 0f, 1f) :
        lighting.IlluminateSample(Color.White, position, 0f);
    internal int LightingSampleSize((int x, int y, int z) chunk) =>
        LightingSampleSize(chunk, lightCenter, lightRadius);

    private static int LightingSampleSize((int x, int y, int z) chunk, (int x, int y, int z)? center, int radius)
    {
        if (!center.HasValue) return 1;
        long distance = Math.Max(Math.Abs((long)chunk.x - center.Value.x),
            Math.Max(Math.Abs((long)chunk.y - center.Value.y), Math.Abs((long)chunk.z - center.Value.z)));
        int level = distance < 3 && radius > 2 ? 0 :
            (int)Math.Min(4, Math.Max(distance / 3,
                radius <= 2 ? (distance * 4 + radius - 1) / Math.Max(1, radius) :
                ((distance - 2) * 4 + radius - 3) / (radius - 2)));
        return 1 << level;
    }

    private void QueueLightingRefresh((int x, int y, int z) key, Chunk chunk)
    {
        foreach (var section in chunk.LightingSections)
            if (daylightPending.Add((key, section))) daylightRefresh.Enqueue((key, section));
    }

    internal void QueueDirtyMesh(Chunk chunk, bool priority, bool directlyChanged = false)
    {
        if (directlyChanged)
        {
            if (queuedChangedMeshes.Add(chunk)) changedMeshes.Enqueue(chunk);
        }
        else if (priority)
        {
            if (queuedPriorityMeshes.Add(chunk)) priorityMeshes.Enqueue(chunk);
        }
        else if (queuedMeshes.Add(chunk))
            dirtyMeshes.Enqueue(chunk);
    }

    private void RefreshDirtyMeshes()
    {
        long start = Stopwatch.GetTimestamp();
        for (int refreshed = 0, examined = 0; refreshed < 2 && examined < 64; examined++)
        {
            Chunk chunk;
            if (changedMeshes.TryDequeue(out chunk))
                queuedChangedMeshes.Remove(chunk);
            else if (priorityMeshes.TryDequeue(out chunk))
                queuedPriorityMeshes.Remove(chunk);
            else if (dirtyMeshes.TryDequeue(out chunk))
                queuedMeshes.Remove(chunk);
            else break;
            var key = ChunkPosition(chunk.Octree.Bounds.Min);
            if (!chunks.TryGetValue(key, out var current) || !ReferenceEquals(chunk, current)) continue;
            if (chunk.FlushOneMeshChange(out bool hasPriority)) QueueDirtyMesh(chunk, hasPriority);
            refreshed++;
            if (Stopwatch.GetElapsedTime(start).TotalMilliseconds >= 4) break;
        }
    }

    internal void ChunkContentsChanged(Chunk chunk)
    {
        var key = ChunkPosition(chunk.Octree.Bounds.Min);
        if (!chunks.TryGetValue(key, out var current) || !ReferenceEquals(chunk, current)) return;
        if (chunk.IsInitialized)
        {
            fluidPrediction?.Activate(chunk);
            foreach (var block in chunk.OfType<Blocks.Block>()) lighting?.Add(block);
            foreach (var emitter in chunk.OfType<IParticleEmitter>()) Particles?.AddEmitter(emitter);
            InvalidateLighting(chunk.Octree.Bounds.Min);
        }
        for (int dx = -1; dx <= 1; dx++)
        for (int dy = -1; dy <= 1; dy++)
        for (int dz = -1; dz <= 1; dz++)
        {
            if (dx == 0 && dy == 0 && dz == 0) continue;
            if (chunks.TryGetValue((key.x + dx, key.y + dy, key.z + dz), out var neighbor))
                neighbor.InvalidateBoundary(-dx, -dy, -dz);
        }
    }

    internal void ChunkBlockChanged(Chunk chunk, (int x, int y, int z) position, Blocks.Block removed, Blocks.Block added)
    {
        var key = ChunkPosition(chunk.Octree.Bounds.Min);
        if (!chunks.TryGetValue(key, out var current) || !ReferenceEquals(chunk, current)) return;
        if (removed != null) lighting?.Remove(removed);
        if (added != null) lighting?.Add(added);
        if (removed is IParticleEmitter removedEmitter) Particles?.RemoveEmitter(removedEmitter);
        if (added is IParticleEmitter addedEmitter) Particles?.AddEmitter(addedEmitter);
        if ((removed != null && (!removed.IsTransparent || removed.Light != null)) ||
            (added != null && (!added.IsTransparent || added.Light != null)))
            InvalidateLighting(new Vector3(position.x, position.y, position.z), true);
        if (!ChunkMesh.ChangesNeighborGeometry(removed) && !ChunkMesh.ChangesNeighborGeometry(added)) return;
        for (int dx = -1; dx <= 1; dx++)
        for (int dy = -1; dy <= 1; dy++)
        for (int dz = -1; dz <= 1; dz++)
        {
            var affected = (position.x + dx, position.y + dy, position.z + dz);
            var neighborKey = ChunkPosition(new Vector3(affected.Item1, affected.Item2, affected.Item3));
            if (neighborKey == key)
                chunk.InvalidatePosition(affected);
            else if (chunks.TryGetValue(neighborKey, out var neighbor))
                neighbor.InvalidatePosition(affected);
        }

    }

    private void InvalidateLighting(Vector3 position, bool prioritize = false)
    {
        var key = ChunkPosition(position);
        lighting?.InvalidateSky(key);
        if (prioritize && chunks.TryGetValue(key, out var changed))
            changed.InvalidateLightingNear(position);
        foreach (var (otherKey, other) in chunks)
            if (Math.Abs(otherKey.x - key.x) <= 1 && Math.Abs(otherKey.z - key.z) <= 1 &&
                otherKey.y <= key.y + 1 && (!prioritize || otherKey != key))
            {
                if (prioritize) other.InvalidateLightingNear(position);
                else other.InvalidateLighting();
            }
    }

    private RemotePlayer TargetPlayer(float range)
    {
        var ray = new Ray(Camera.Position, Camera.Forward);
        float limit = range;
        RemotePlayer target = null;
        foreach (var remote in players.Values)
        {
            float? distance = ray.Intersects(remote.Bounds);
            if (distance.HasValue && distance.Value < limit)
            {
                limit = distance.Value;
                target = remote;
            }
        }
        if (target == null) return null;
        var end = ray.Position + ray.Direction * limit;
        var bounds = new BoundingBox(Vector3.Min(ray.Position, end), Vector3.Max(ray.Position, end));
        foreach (var chunk in ChunksIntersecting(bounds))
            if (chunk.Octree.Raycast(ray, MathF.BitIncrement(limit), out _, out float distance) && distance <= limit)
                return null;
        return target;
    }

    public override void Draw(GameTime gameTime)
    {
        RefreshDirtyMeshes();
        ViewFrustum.Matrix = Camera.View * Camera.Projection;
        SunShadows.SetWorldLight(WorldLight);
        SunShadows.Render(ShadowChunks, Camera, (float)WorldTime.NormalizedTime, gameTime);
        skyRenderer.Draw(Camera, (float)WorldTime.NormalizedTime);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            GameSettings.TextureQualityChanged -= OnTextureQualityChanged;
            GameSettings.AmbientOcclusionChanged -= OnAmbientOcclusionChanged;
            textureRefreshChunks.Clear();
            daylightRefresh.Clear();
            daylightPending.Clear();
            dirtyMeshes.Clear();
            priorityMeshes.Clear();
            changedMeshes.Clear();
            queuedMeshes.Clear();
            queuedPriorityMeshes.Clear();
            queuedChangedMeshes.Clear();
            skyRenderer?.Dispose();
            SunShadows?.Dispose();
            ItemRenderer?.Dispose();
            ChunkEffect?.Dispose();
            CutoutEffect?.Dispose();
        }
        base.Dispose(disposing);
    }

    public bool IsChunkReady(Vector3 position)
    {
        var key = ChunkPosition(position);
        return loadedChunks.Contains(key) && (!chunks.TryGetValue(key, out var chunk) || chunk.IsReady);
    }

    public const int InitialChunkCount = 27;
    public int InitialChunksReady
    {
        get
        {
            if (!HasInitialState) return 0;
            var center = ChunkPosition(Player.Position);
            int ready = 0;
            for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
            for (int z = -1; z <= 1; z++)
                if (IsChunkReady(new Vector3((center.x + x) * WorldSettings.ChunkSize,
                    (center.y + y) * WorldSettings.ChunkSize, (center.z + z) * WorldSettings.ChunkSize)))
                    ready++;
            return ready;
        }
    }

    internal (int received, int requested) DebugChunkCounts => (loadedChunks.Count, requestedChunks.Count);

    internal static (int x, int y, int z) ChunkPosition(Vector3 position) =>
        ((int)Math.Floor(position.X / WorldSettings.ChunkSize),
         (int)Math.Floor(position.Y / WorldSettings.ChunkSize),
         (int)Math.Floor(position.Z / WorldSettings.ChunkSize));

    private static (int x, int y, int z) StreamingCenter(Vector3 position, (int x, int y, int z)? current)
    {
        var next = ChunkPosition(position);
        if (current is not { } previous) return next;
        const float margin = 0.25f;
        static int Axis(float value, int old, int next) =>
            value >= old * WorldSettings.ChunkSize - margin &&
            value < (old + 1f) * WorldSettings.ChunkSize + margin ? old : next;
        return (Axis(position.X, previous.x, next.x), Axis(position.Y, previous.y, next.y),
            Axis(position.Z, previous.z, next.z));
    }

    private void UpdateChunks(double elapsedSeconds)
    {
        if (double.IsFinite(elapsedSeconds) && elapsedSeconds > 0) chunkClock += elapsedSeconds;
        var position = Player.Position;
        var center = StreamingCenter(position, currentChunk);
        int newLightRadius = Math.Clamp(GameSettings.Current.RenderDistance, WorldSettings.MinRenderDistance, WorldSettings.MaxRenderDistance);
        if (lightCenter != center || lightRadius != newLightRadius)
        {
            foreach (var (key, chunk) in chunks)
                if (LightingSampleSize(key, lightCenter, lightRadius) != LightingSampleSize(key, center, newLightRadius))
                    QueueLightingRefresh(key, chunk);
            lightCenter = center;
            lightRadius = newLightRadius;
            lighting.TrimSky(center, newLightRadius);
        }
        int radius = Math.Clamp(GameSettings.Current.RenderDistance, WorldSettings.MinRenderDistance, WorldSettings.MaxRenderDistance);
        bool InRange((int x, int y, int z) p) =>
            Math.Abs((long)p.x - center.Item1) <= radius &&
            Math.Abs((long)p.y - center.Item2) <= radius &&
            Math.Abs((long)p.z - center.Item3) <= radius;
        if (currentChunk != center || currentRenderDistance != radius)
        {
            if (IsLoading) initialAreaRequested = false;
            currentChunk = center;
            currentRenderDistance = radius;
            Camera.FarPlane = Math.Max(100f, (radius + 1) * WorldSettings.ChunkSize * MathF.Sqrt(3));
            Player.NetworkSync.SendTransform(position, Camera.Rotation);
            foreach (var key in loadedChunks.Where(key => !InRange(key)).ToArray())
            {
                Client.TrySend(new(BlockInteractionProtocol.UnloadCode, new ChunkRequestData { X = key.x, Y = key.y, Z = key.z }.Serialize()));
                BlockPredictions.ForgetChunk(key);
                fluidPrediction.ForgetChunk(key);
                if (chunks.TryGetValue(key, out var chunk))
                {
                    foreach (var block in chunk.OfType<Blocks.Block>()) lighting.Remove(block);
                    foreach (var emitter in chunk.OfType<IParticleEmitter>()) Particles?.RemoveEmitter(emitter);
                    Remove(chunk);
                    chunks.Remove(key);
                    InvalidateLighting(new Vector3(key.x * WorldSettings.ChunkSize,
                        key.y * WorldSettings.ChunkSize, key.z * WorldSettings.ChunkSize));
                }
            }
            requestedChunks.RemoveWhere(key => !InRange(key));
            loadedChunks.RemoveWhere(key => !InRange(key));
            for (int x = -radius; x <= radius; x++)
            for (int z = -radius; z <= radius; z++)
            for (int y = -radius; y <= radius; y++)
                requestedChunks.Add((center.Item1 + x, center.Item2 + y, center.Item3 + z));
            areaNeedsRequest = true;
            areaRequestPending = false;
            areaLastProgress = chunkClock - 1;
        }
        if (areaRequestPending && chunkClock - areaLastProgress >= 120)
        {
            Console.Error.WriteLine("Chunk area request timed out; retrying.");
            areaRequestPending = false;
            areaNeedsRequest = true;
        }
        if (areaNeedsRequest && !areaRequestPending && chunkClock - areaLastProgress >= 1)
        {
            int id = unchecked(++areaRequestId);
            int requestRadius = IsLoading && !initialAreaRequested ? WorldSettings.MinRenderDistance : radius;
            areaRequestPending = Client.TrySend(new(ChunkBatchProtocol.AreaCode,
                ChunkBatchProtocol.WriteAreaRequest(id, center.x, center.y, center.z, requestRadius)));
            if (areaRequestPending) initialAreaRequested = true;
            areaNeedsRequest = !areaRequestPending;
            areaLastProgress = chunkClock;
        }
    }
}
