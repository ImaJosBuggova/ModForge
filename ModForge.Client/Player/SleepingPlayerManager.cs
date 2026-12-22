using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;
using ModForge.Client.World;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Client.Entities;

public sealed class SleepingPlayerManager(GameScene scene)
{
    private readonly Dictionary<int, RemotePlayer> sleepers = new();
    private bool previousKeyDown;
    public Func<int, bool> RequestInspect { get; set; }

    public bool Process(NetworkPacket packet)
    {
        if (packet.Code == SleepingPlayerProtocol.State)
        {
            if (packet.Data.Length < 28) return true;
            int nameLength = BinaryPrimitives.ReadInt32LittleEndian(packet.Data.AsSpan(4, 4));
            if (nameLength < 1 || nameLength > 256 || packet.Data.Length != 28 + nameLength) return true;
            try { _ = new UTF8Encoding(false, true).GetString(packet.Data, 8, nameLength); }
            catch (DecoderFallbackException) { return true; }
            var state = packet.AsType<SleepingPlayerData>();
            var transform = state.Transform;
            if (state.Id <= 0 || !float.IsFinite(transform.PositionX) || !float.IsFinite(transform.PositionY) ||
                !float.IsFinite(transform.PositionZ) || !float.IsFinite(transform.RotationX) || !float.IsFinite(transform.RotationY) ||
                Math.Abs(transform.PositionX) > 10_000_000 || Math.Abs(transform.PositionY) > 10_000_000 ||
                Math.Abs(transform.PositionZ) > 10_000_000) return true;
            var playerState = new PlayerStateData { Id = state.Id, Username = state.Username, Transform = state.Transform };
            if (sleepers.TryGetValue(state.Id, out var sleeper)) sleeper.Apply(playerState, true);
            else
            {
                sleeper = new RemotePlayer(scene, playerState, true);
                sleepers.Add(state.Id, sleeper);
                scene.Add(sleeper);
            }
            return true;
        }
        if (packet.Code == SleepingPlayerProtocol.Removal)
        {
            if (packet.Data.Length != sizeof(int)) return true;
            var id = packet.AsType<SleepingPlayerIdData>().Id;
            if (sleepers.Remove(id, out var sleeper)) scene.Remove(sleeper);
            scene.Inventory?.SleeperRemoved(id);
            return true;
        }
        return false;
    }

    public void Update()
    {
        HandleInput(Keyboard.GetState(), scene.Game.IsActive);
    }

    internal void HandleInput(KeyboardState keyboard, bool active)
    {
        bool keyDown = keyboard.IsKeyDown(Keys.F);
        bool pressed = keyDown && !previousKeyDown;
        previousKeyDown = keyDown;
        if (!pressed || !active || scene.IsPaused || !scene.HasInitialState || scene.Player.IsDead) return;

        var ray = new Ray(scene.Camera.Position, scene.Camera.Forward);
        float distance = Player.MaxBlockSelectDistance;
        RemotePlayer target = null;
        foreach (var sleeper in sleepers.Values)
        {
            var hit = ray.Intersects(sleeper.Bounds);
            if (hit.HasValue && hit.Value <= distance)
            {
                distance = hit.Value;
                target = sleeper;
            }
        }
        if (target == null || !ChunksReady(ray, distance)) return;
        foreach (var block in scene.OfType<Chunk>().SelectMany(chunk => chunk.OfType<Block>()))
        {
            var hit = ray.Intersects(block.BoundingBox);
            if (hit.HasValue && hit.Value < distance) return;
        }

        scene.Player.NetworkSync.SendTransform(scene.Player.Position, scene.Camera.Rotation);
        if (RequestInspect != null) RequestInspect(target.Id);
        else Client.TrySend(new(SleepingPlayerProtocol.OpenInventory, new SleepingPlayerIdData { Id = target.Id }.Serialize()));
    }

    private bool ChunksReady(Ray ray, float distance)
    {
        int size = WorldSettings.ChunkSize;
        Vector3 end = ray.Position + ray.Direction * distance;
        Vector3 min = Vector3.Min(ray.Position, end);
        Vector3 max = Vector3.Max(ray.Position, end);
        for (int x = (int)Math.Floor((min.X - 0.5f) / size); x <= (int)Math.Floor((max.X + 0.5f) / size); x++)
        for (int y = (int)Math.Floor((min.Y - 0.5f) / size); y <= (int)Math.Floor((max.Y + 0.5f) / size); y++)
        for (int z = (int)Math.Floor((min.Z - 0.5f) / size); z <= (int)Math.Floor((max.Z + 0.5f) / size); z++)
        {
            var origin = new Vector3(x * size, y * size, z * size);
            var box = new BoundingBox(origin - new Vector3(0.5f), origin + new Vector3(size + 0.5f));
            var hit = ray.Intersects(box);
            if (hit.HasValue && hit.Value <= distance && !scene.IsChunkReady(origin + new Vector3(size / 2f)))
                return false;
        }
        return true;
    }
}