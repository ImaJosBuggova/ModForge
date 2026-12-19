using System;
using System.Collections.Generic;
using System.Linq;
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

public class GameScene(ModForge modForge) : Scene(modForge)
{
    public PlayerEntity Player { get; private set; }
    public PlayerHUD PlayerHUD { get; private set; }
    public InputManager InputManager { get; private set; } = new InputManager(modForge);
    private GameMenu gameMenu;
    public GameChat Chat { get; private set; }
    public InventoryController Inventory { get; private set; }
    public SleepingPlayerManager SleepingPlayers { get; private set; }
    private SkyRenderer skyRenderer;
    private FirstPersonHand hand;
    public ItemRenderer ItemRenderer { get; private set; }
    private ArrowEffects arrowEffects;
    public PlayerVisualFeedback VisualFeedback { get; } = new();
    public EntityManager Entities { get; private set; }
    private int sentRenderDistance;
    public WorldTimeTracker WorldTime { get; } = new();
    public BoundingFrustum ViewFrustum { get; } = new(Matrix.Identity);
    public BasicEffect ChunkEffect { get; private set; }
    public WeatherTracker Weather { get; } = new();
    public WeatherRenderer WeatherRenderer { get; private set; }
    public float WorldLight => MathHelper.Lerp(0.18f, 1f, SkyRenderer.Daylight((float)WorldTime.NormalizedTime));
    public bool IsMenuOpen => gameMenu?.IsOpen ?? false;
    public bool IsPaused => (gameMenu?.BlocksGameplay ?? false) || (Chat?.BlocksGameplay ?? false) ||
        (Inventory?.BlocksGameplay ?? false);
    private readonly Dictionary<int, RemotePlayer> players = new();
    private readonly Dictionary<(int x, int y, int z), Chunk> chunks = new();
    private readonly HashSet<(int x, int y, int z)> requestedChunks = new();
    private readonly HashSet<(int x, int y, int z)> loadedChunks = new();
    private readonly Dictionary<(int x, int y, int z), double> inFlightChunks = new();
    private Queue<(int x, int y, int z)> pendingChunks = new();
    private const int MaxInFlightChunks = 8;
    private const double ChunkRequestTimeout = 15;
    private double chunkClock;
    private double miningTimer;
    private int currentRenderDistance;
    private (int x, int y, int z)? currentChunk;
    public bool HasInitialState { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        DrawOrder = -100;
        skyRenderer = new SkyRenderer(GraphicsDevice);
        ChunkEffect = new BasicEffect(GraphicsDevice) { TextureEnabled = true, LightingEnabled = false };
        Player = new PlayerEntity(this) { Position = new Vector3(0, 1, 0) };
        ItemRenderer = new ItemRenderer(this);
        ItemRenderer.WarmIcons();
        Inventory = new InventoryController(this);
        Add(Inventory);
        SleepingPlayers = new SleepingPlayerManager(this) { RequestInspect = Inventory.RequestInspect };
        Entities = new EntityManager(this);
        PlayerHUD = new PlayerHUD(this) { DrawOrder = 3, UpdateOrder = -5 };
        InputManager.UpdateOrder = -20;
        Game.Components.Add(InputManager);
        Add(Player);
        Game.Components.Add(PlayerHUD);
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
        Game.IsMouseVisible = false;
        Game.LockMouse = true;
    }

    public override void Update(GameTime gameTime)
    {
        if (!ReferenceEquals(Game.Scene, this)) return;
        WorldTime.Update(gameTime.ElapsedGameTime.TotalSeconds);
        VisualFeedback.Update((float)gameTime.ElapsedGameTime.TotalSeconds);
        while (Client.TryReceive(out var packet))
        {
            if (WorldTime.Process(packet)) continue;
            if (Weather.Process(packet)) continue;
            if (arrowEffects.Process(packet)) continue;
            if (VisualFeedback.Process(packet, players) || Entities.Process(packet)) continue;
            if (Inventory.Process(packet) || SleepingPlayers.Process(packet)) continue;
            if (BlockInteractionController.Process(packet, ApplyBlockUpdate)) continue;
            if (packet.Code == ChatProtocol.ServerMessage)
                Chat.AddMessage(System.Text.Encoding.UTF8.GetString(packet.Data));
            else if (packet.Code == 1)
            {
                var data = packet.AsType<ChunkData>();
                var key = (data.X, data.Y, data.Z);
                inFlightChunks.Remove(key);
                if (requestedChunks.Contains(key) && !chunks.ContainsKey(key))
                {
                    var chunk = new Chunk(this, packet.Data);
                    chunks.Add(key, chunk);
                    if (chunk.IsReady) AddLocal(chunk);
                    else Add(chunk);
                    loadedChunks.Add(key);
                }
                else if (!requestedChunks.Contains(key))
                    Client.TrySend(new(BlockInteractionProtocol.UnloadCode, new ChunkRequestData { X = key.X, Y = key.Y, Z = key.Z }.Serialize()));
            }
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
                Game.IsMouseVisible = Player.IsDead || gameMenu.IsOpen || Inventory.IsOpen;
                Game.LockMouse = !Game.IsMouseVisible;
            }
            else if (packet.Code == 5)
            {
                var transform = packet.AsType<PlayerTransformData>();
                Player.Position = new Vector3(transform.PositionX, transform.PositionY, transform.PositionZ);
                Player.Physics.Reset();
                Camera.Rotation = new Quaternion(transform.RotationX, transform.RotationY, 0, 0);
                currentChunk = null;
                HasInitialState = true;
            }
            else if (packet.Code == 6)
            {
                var correction = packet.AsType<MovementCorrectionData>();
                Player.Position = new Vector3(correction.Transform.PositionX, correction.Transform.PositionY, correction.Transform.PositionZ);
                Player.Physics.Reset();
                Camera.Rotation = new Quaternion(correction.Transform.RotationX, correction.Transform.RotationY, 0, 0);
                currentChunk = null;
                Client.TrySend(new(6, new PlayerIdData { Id = correction.Id }.Serialize()));
                Console.WriteLine("Server corrected invalid movement.");
            }
        }

        SleepingPlayers.Update();
        if (!HasInitialState || Player.IsDead) return;
        int renderDistance = Math.Clamp(GameSettings.Current.RenderDistance, WorldSettings.MinRenderDistance, WorldSettings.MaxRenderDistance);
        if (sentRenderDistance != renderDistance && Client.TrySend(new(15, [(byte)renderDistance])))
            sentRenderDistance = renderDistance;
        VisualFeedback.UpdateSelectedSlot(PlayerHUD.SelectedSlot);
        UpdateChunks(gameTime.ElapsedGameTime.TotalSeconds);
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

    internal void HandleCombatInput(bool hit, bool use)
    {
        if (Inventory.Own != null)
        {
            int slot = PlayerHUD.SelectedSlot;
            var held = Inventory.Own.Slots[slot];
            bool bow = held?.ItemId == CombatProtocol.Bow;
            var aimedPlayer = TargetPlayer(bow && hit ? CombatProtocol.BowRange : CombatProtocol.MeleeRange);
            if (BlockInteractionController.HandleInput(this, hit && !bow, use, aimedPlayer != null))
            {
                if (hit) hand.Swing();
                return;
            }
            if (hit)
            {
                hand.Swing();
                if (bow && !Inventory.Own.Slots.Any(item => item?.ItemId == CombatProtocol.Arrow))
                    Chat.AddMessage("No arrows.");
                else
                {
                    var target = aimedPlayer;
                    if (target != null || bow)
                    {
                        PlayerNetworkSync.SendTransform(Player.Position, Camera.Rotation);
                        Client.TrySend(new(CombatProtocol.RequestCode, CombatProtocol.Request(
                            bow ? CombatProtocol.Shoot : CombatProtocol.Melee, (byte)slot, target?.Id ?? 0)));
                    }
                }
            }
            else if (held == null && use)
            {
                var target = aimedPlayer;
                if (target != null)
                {
                    PlayerNetworkSync.SendTransform(Player.Position, Camera.Rotation);
                    Client.TrySend(new(CombatProtocol.RequestCode, CombatProtocol.Request(CombatProtocol.Heal, (byte)slot, target.Id)));
                }
            }
        }
    }

    internal bool TryGetRemotePlayer(int id, out RemotePlayer player) => players.TryGetValue(id, out player);

    private void ApplyBlockUpdate(BlockInteractionUpdate update)
    {
        var key = ChunkPosition(new Vector3(update.X, update.Y, update.Z));
        if (chunks.TryGetValue(key, out var chunk)) chunk.ApplyUpdate(update);
    }

    private RemotePlayer TargetPlayer(float range)
    {
        var ray = new Ray(Camera.Position, Camera.Forward);
        float limit = range;
        foreach (var chunk in chunks.Values)
            if (chunk.Octree.Raycast(ray, limit, out _, out float distance)) limit = distance;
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
        return target;
    }

    public override void Draw(GameTime gameTime)
    {
        ViewFrustum.Matrix = Camera.View * Camera.Projection;
        skyRenderer.Draw(Camera, (float)WorldTime.NormalizedTime);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            skyRenderer?.Dispose();
            ItemRenderer?.Dispose();
            ChunkEffect?.Dispose();
        }
        base.Dispose(disposing);
    }

    public bool IsChunkReady(Vector3 position)
    {
        var key = ChunkPosition(position);
        return loadedChunks.Contains(key) && chunks.TryGetValue(key, out var chunk) && chunk.IsReady;
    }

    private static (int x, int y, int z) ChunkPosition(Vector3 position) =>
        ((int)Math.Floor(position.X / WorldSettings.ChunkSize),
         (int)Math.Floor(position.Y / WorldSettings.ChunkSize),
         (int)Math.Floor(position.Z / WorldSettings.ChunkSize));

    private void UpdateChunks(double elapsedSeconds)
    {
        if (double.IsFinite(elapsedSeconds) && elapsedSeconds > 0) chunkClock += elapsedSeconds;
        var position = Player.Position;
        var center = ChunkPosition(position);
        int radius = Math.Clamp(GameSettings.Current.RenderDistance, WorldSettings.MinRenderDistance, WorldSettings.MaxRenderDistance);
        bool InRange((int x, int y, int z) p) =>
            Math.Abs((long)p.x - center.Item1) <= radius &&
            Math.Abs((long)p.y - center.Item2) <= WorldSettings.VerticalChunkRange &&
            Math.Abs((long)p.z - center.Item3) <= radius;
        if (currentChunk != center || currentRenderDistance != radius)
        {
            currentChunk = center;
            currentRenderDistance = radius;
            Camera.FarPlane = Math.Max(100f, (radius + 1) * WorldSettings.ChunkSize * 1.5f);
            PlayerNetworkSync.SendTransform(position, Camera.Rotation);
            foreach (var key in chunks.Keys.Where(key => !InRange(key)).ToArray())
            {
                Client.TrySend(new(BlockInteractionProtocol.UnloadCode, new ChunkRequestData { X = key.x, Y = key.y, Z = key.z }.Serialize()));
                Remove(chunks[key]);
                chunks.Remove(key);
            }
            requestedChunks.RemoveWhere(key => !InRange(key));
            loadedChunks.RemoveWhere(key => !InRange(key));
            foreach (var key in inFlightChunks.Keys.Where(key => !InRange(key)).ToArray())
                inFlightChunks.Remove(key);
            foreach (var key in inFlightChunks.Keys.Where(InRange)) requestedChunks.Add(key);
            var candidates = new List<(int x, int y, int z)>();
            for (int x = -radius; x <= radius; x++)
            for (int z = -radius; z <= radius; z++)
            for (int y = -WorldSettings.VerticalChunkRange; y <= WorldSettings.VerticalChunkRange; y++)
            {
                var key = (center.Item1 + x, center.Item2 + y, center.Item3 + z);
                if (!requestedChunks.Contains(key)) candidates.Add(key);
            }
            pendingChunks = new Queue<(int x, int y, int z)>(candidates
                .OrderBy(key => (long)(key.x - center.Item1) * (key.x - center.Item1) +
                                (long)(key.z - center.Item3) * (key.z - center.Item3))
                .ThenBy(key => Math.Abs(key.y - center.Item2)));
        }
        foreach (var key in inFlightChunks.Where(entry => chunkClock - entry.Value >= ChunkRequestTimeout)
                     .Select(entry => entry.Key).ToArray())
        {
            inFlightChunks.Remove(key);
            if (InRange(key) && !chunks.ContainsKey(key))
            {
                requestedChunks.Remove(key);
                pendingChunks.Enqueue(key);
            }
        }
        while (inFlightChunks.Count < MaxInFlightChunks && pendingChunks.Count > 0)
        {
            var key = pendingChunks.Dequeue();
            if (!InRange(key) || !requestedChunks.Add(key)) continue;
            if (Client.TrySend(new(1, new ChunkRequestData { X = key.x, Y = key.y, Z = key.z }.Serialize())))
                inFlightChunks[key] = chunkClock;
            else requestedChunks.Remove(key);
        }
    }
}
