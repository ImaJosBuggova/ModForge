using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Entities;
using PlayerEntity = ModForge.Client.Entities.Player;
using ModForge.Client.Scenes;
using ModForge.Core.Network;
using ModForge.Core;

namespace ModForge.Client.App.World;

public static class BlockInteractionController
{
    private static readonly (int x, int y, int z)[] Offsets =
        [(-1, 0, 0), (1, 0, 0), (0, -1, 0), (0, 1, 0), (0, 0, -1), (0, 0, 1)];
    public static bool Process(NetworkPacket packet, Action<BlockInteractionUpdate> apply)
    {
        if (packet.Code != BlockInteractionProtocol.UpdateCode) return false;
        if (BlockInteractionProtocol.TryReadUpdate(packet.Data, out var update)) apply(update);
        return true;
    }

    public static bool HandleInput(GameScene scene, bool hit, bool use, bool playerTargeted)
    {
        if ((!hit && !use) || playerTargeted || scene.Player.SelectedBlock is not { } block ||
            scene.Inventory.Own == null || !scene.HasInitialState || scene.Player.IsDead || scene.IsPaused) return false;
        int slot = scene.PlayerHUD.SelectedSlot;
        var item = scene.Inventory.ItemAt(slot);
        if (!hit && !BlockItems.IsBlock(item)) return false;
        var ray = new Ray(scene.Camera.Position, scene.Camera.Forward);
        if (!Face(ray, block.BoundingBox, out byte face)) return false;
        var position = block.Position;
        var request = new BlockInteractionRequest(hit ? BlockInteractionProtocol.Mine : BlockInteractionProtocol.Place,
            (int)position.X, (int)position.Y, (int)position.Z, face, (byte)slot);
        if (hit && !scene.BlockPredictions.CanMine()) return true;
        scene.Player.NetworkSync.SendTransform(scene.Player.Position, scene.Camera.Rotation);
        int id = scene.BlockPredictions.NextId();
        byte[] payload = new byte[BlockInteractionProtocol.RequestSize + 4];
        BlockInteractionProtocol.WriteRequest(request).CopyTo(payload, 0);
        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(BlockInteractionProtocol.RequestSize), id);
        if (!Client.TrySend(new(BlockInteractionProtocol.PredictedRequestCode, payload))) return false;
        if (hit) scene.BlockPredictions.MineSent();
        var offset = hit ? (0, 0, 0) : Offsets[face];
        var key = (request.X + offset.Item1, request.Y + offset.Item2, request.Z + offset.Item3);
        int damage = hit && item != null ? Math.Max(1, item.PredictMiningDamage(block)) : 1;
        int placementHealth = 20;
        Type placementType = item?.BlockType;
        if (!hit && placementType != null && typeof(Blocks.IOrientedBlock).IsAssignableFrom(placementType))
        {
            using var preview = (Blocks.Block)Activator.CreateInstance(placementType, scene);
            placementType = ((Blocks.IOrientedBlock)preview).PredictPlacementType(face);
            placementHealth = preview.MaxHealth;
        }
        if (hit || placementType != null)
            scene.BlockPredictions.Predict(id, key, hit, placementType?.FullName, damage, placementHealth);
        return true;
    }

    public sealed class BlockPredictions(GameScene scene)
    {
        private sealed record Pending(int Id, bool Mine, string Type, string ReplacedFluid, int Damage,
            int PlacementHealth, double Started);
        private sealed class State
        {
            public BlockInteractionUpdate Confirmed;
            public readonly List<Pending> Pending = [];
            public bool BreakEmitted;
        }

        private readonly Dictionary<(int x, int y, int z), State> states = new();
        private int nextId;
        private double clock;
        private long lastMineTicks;
        public int NextId() => nextId = nextId == int.MaxValue ? 1 : nextId + 1;
        public bool CanMine() => lastMineTicks == 0 || Stopwatch.GetElapsedTime(lastMineTicks).TotalSeconds >= 0.2;
        internal bool HasPending((int x, int y, int z) key) => states.ContainsKey(key);
        public void MineSent() => lastMineTicks = Stopwatch.GetTimestamp();

        public void Predict(int id, (int x, int y, int z) key, bool mine, string type, int damage, int placementHealth = 20)
        {
            if (!scene.IsChunkInitialized(key)) return;
            var block = scene.GetChunkBlock(key);
            if (!states.TryGetValue(key, out var state))
            {
                if ((mine && block == null) || (!mine && (type == null || (block != null && !block.IsFluid)))) return;
                state = new State { Confirmed = Snapshot(key, block) };
                states.Add(key, state);
            }
            state.Pending.Add(new Pending(id, mine, type, block?.IsFluid == true ? block.GetType().FullName : null,
                damage, placementHealth, clock));
            if (mine && block != null && block.Health.Value <= damage) EmitBreak(state, block);
            Render(key, state);
        }

        public void ApplyServer(BlockInteractionUpdate update)
        {
            scene.ConfirmFluidUpdate(update);
            var key = (update.X, update.Y, update.Z);
            if (states.TryGetValue(key, out var state))
            {
                if (update.Health == 0 && state.Confirmed.Health > 0) EmitBreak(state, scene.GetChunkBlock(key));
                state.Confirmed = update;
                Render(key, state);
            }
            else
            {
                if (update.Health == 0 && scene.Particles != null && scene.GetChunkBlock(key) is { IsFluid: false } block)
                    block.EmitBreakParticles(scene.Particles);
                scene.ApplyBlockUpdate(update);
            }
        }

        public bool Process(NetworkPacket packet)
        {
            if (packet.Code != BlockInteractionProtocol.PredictionResultCode) return false;
            if (!BlockInteractionProtocol.TryReadPredictionResult(packet.Data, out int id, out var updates))
            {
                Console.Error.WriteLine("Invalid block prediction response.");
                return true;
            }
            var update = updates.Length > 0 ? updates[0] : null;
            foreach (var (key, state) in states.ToArray())
            {
                if (!state.Pending.Any(p => p.Id == id)) continue;
                if (update != null && (update.X, update.Y, update.Z) != key)
                {
                    Console.Error.WriteLine("Block prediction response coordinates do not match.");
                    return true;
                }
                for (int i = 1; i < updates.Length; i++) ApplyServer(updates[i]);
                state.Pending.RemoveAll(p => p.Id == id);
                if (update != null)
                {
                    if (update.Health == 0 && state.Confirmed.Health > 0) EmitBreak(state, scene.GetChunkBlock(key));
                    scene.ConfirmFluidUpdate(update);
                    state.Confirmed = update;
                }
                Render(key, state);
                if (state.Pending.Count == 0) states.Remove(key);
                return true;
            }
            for (int i = 1; i < updates.Length; i++) ApplyServer(updates[i]);
            if (update != null) ApplyServer(update);
            return true;
        }

        public void Update(double delta)
        {
            if (double.IsFinite(delta) && delta > 0) clock += delta;
            foreach (var (key, state) in states.ToArray())
            {
                if (state.Pending.Count == 0 || clock - state.Pending[0].Started < 5) continue;
                Console.Error.WriteLine("Block prediction timed out; restoring the last confirmed state.");
                scene.ApplyBlockUpdate(state.Confirmed);
                states.Remove(key);
            }
        }

        public void ForgetChunk((int x, int y, int z) chunk)
        {
            foreach (var key in states.Keys.Where(key =>
                (int)Math.Floor((double)key.x / WorldSettings.ChunkSize) == chunk.x &&
                (int)Math.Floor((double)key.y / WorldSettings.ChunkSize) == chunk.y &&
                (int)Math.Floor((double)key.z / WorldSettings.ChunkSize) == chunk.z).ToArray())
                states.Remove(key);
        }

        private void Render((int x, int y, int z) key, State state)
        {
            var value = state.Confirmed;
            foreach (var pending in state.Pending)
            {
                if (pending.Mine && value.Health > 0)
                    value = value.Health <= pending.Damage ? new(key.x, key.y, key.z, "", 0) :
                        value with { Health = value.Health - pending.Damage };
                else if (!pending.Mine && pending.Type != null &&
                         (value.Health == 0 || (pending.ReplacedFluid != null && value.Type == pending.ReplacedFluid)))
                    value = new(key.x, key.y, key.z, pending.Type, pending.PlacementHealth);
            }
            scene.ApplyBlockUpdate(value);
        }

        private BlockInteractionUpdate Snapshot((int x, int y, int z) key, Blocks.Block block) =>
            block == null ? new(key.x, key.y, key.z, "", 0) :
                new(key.x, key.y, key.z, block.GetType().FullName, block.Health.Value,
                    block.Parent is Chunk chunk && chunk.IsSurfaceBlock(key));

        private void EmitBreak(State state, Blocks.Block block)
        {
            if (state.BreakEmitted || block == null || block.IsFluid || scene.Particles == null) return;
            block.EmitBreakParticles(scene.Particles);
            state.BreakEmitted = true;
        }
    }

    private static bool Face(Ray ray, BoundingBox box, out byte face)
    {
        float near = 0, far = PlayerEntity.MaxBlockSelectDistance;
        int selected = -1;
        for (int axis = 0; axis < 3; axis++)
        {
            float origin = axis == 0 ? ray.Position.X : axis == 1 ? ray.Position.Y : ray.Position.Z;
            float direction = axis == 0 ? ray.Direction.X : axis == 1 ? ray.Direction.Y : ray.Direction.Z;
            float min = axis == 0 ? box.Min.X : axis == 1 ? box.Min.Y : box.Min.Z;
            float max = axis == 0 ? box.Max.X : axis == 1 ? box.Max.Y : box.Max.Z;
            if (Math.Abs(direction) < 0.000001f)
            {
                if (origin < min || origin > max) { face = 0; return false; }
                continue;
            }
            float first = (min - origin) / direction, second = (max - origin) / direction;
            float entry = Math.Min(first, second);
            if (entry > near) { near = entry; selected = axis * 2 + (first > second ? 1 : 0); }
            far = Math.Min(far, Math.Max(first, second));
            if (near > far) { face = 0; return false; }
        }
        face = (byte)Math.Max(selected, 0);
        return selected >= 0;
    }
}