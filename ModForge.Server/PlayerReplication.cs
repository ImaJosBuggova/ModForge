using System.Text;
using System.Diagnostics;
using System.Numerics;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server.Model;

namespace ModForge.Server;

public sealed class PlayerReplication(DbFactory dbFactory, WorldGeometry geometry)
{
    private const float AttackRange = 5f;
    private const int AttackDamage = 4;
    private static readonly TimeSpan AttackCooldown = TimeSpan.FromSeconds(0.5);
    private const int SwordDamage = 7;
    private const int ArrowDamage = 6;
    private const int HealAmount = 4;

    public void Login(NetworkPlayer connection, string username)
    {
        if (connection.Player != null || string.IsNullOrWhiteSpace(username) || username.Length > 128 ||
            Encoding.UTF8.GetByteCount(username) > 256 || username.Any(char.IsControl) ||
            Server.Players.Keys.Any(p => p != connection && p.Player?.Username == username))
        {
            Console.WriteLine($"Rejected duplicate or invalid login: {username}");
            connection.Client.Close();
            return;
        }

        var ctx = dbFactory.CreateDbContext();
        connection.DbContext = ctx;
        var player = ctx.Players.FirstOrDefault(x => x.Username == username);
        if (player == null)
        {
            player = ctx.Players.Add(new Player { Username = username, PositionY = 1 }).Entity;
            ctx.SaveChanges();
        }
        if (player.Health <= 0)
        {
            player.Health = 20;
            player.PositionX = 0;
            player.PositionY = 1;
            player.PositionZ = 0;
            player.RotationX = 0;
            player.RotationY = 0;
            ctx.SaveChanges();
        }
        connection.Player = player;
        connection.Stats.Get<int>("Health").Value = player.Health;
        connection.Transform = new PlayerTransformData
        {
            PositionX = (float)player.PositionX, PositionY = (float)player.PositionY,
            PositionZ = (float)player.PositionZ, RotationX = (float)player.RotationX,
            RotationY = (float)player.RotationY
        };
        connection.HasTransform = true;
        ResetMovement(connection);
        connection.LastTransformSaveTicks = Stopwatch.GetTimestamp();
        NotifyInventoryChanged(connection);
        Send(connection, new(5, connection.Transform.Serialize()));
        Send(connection, new(ServerTickProtocol.Code, ServerTickProtocol.Write(Server.Settings.TicksPerSecond)));
        SendHealth(connection);
        Server.WorldTime.SendTo(connection);
        foreach (var other in Server.Players.Keys.Where(x => x.Connected))
            Send(other, new(0, Encoding.UTF8.GetBytes($"{username} joined the game")));
        Console.WriteLine($"{username} joined the game");
        AnnounceNewPlayer(connection);
    }

    public bool UpdateTransform(NetworkPlayer connection, PlayerTransformData transform)
    {
        if (connection.Player == null || connection.Stats.Get<int>("Health").Value <= 0 ||
            connection.AwaitingCorrection) return false;
        var old = Position(connection.Transform);
        var next = Position(transform);
        double elapsed = Math.Min(1, Stopwatch.GetElapsedTime(connection.LastMovementTicks).TotalSeconds);
        connection.LastMovementTicks = Stopwatch.GetTimestamp();
        connection.MovementCredit = Math.Min(7.875, connection.MovementCredit + elapsed * 7.875);
        connection.UpCredit = Math.Min(10.5, connection.UpCredit + elapsed * 10.5);
        connection.DownCredit = Math.Min(55.5, connection.DownCredit + elapsed * 55);
        double horizontal = Math.Sqrt(Math.Pow(next.X - old.X, 2) + Math.Pow(next.Z - old.Z, 2));
        float vertical = next.Y - old.Y;
        bool swimming = geometry.IntersectsFluid(old) || geometry.IntersectsFluid(next);
        // A step under half a block cannot tunnel through a block, so the (most expensive) swept
        // path checks are only needed for large moves; this keeps small-step validation cheap.
        bool bigMove = horizontal > 0.5f || Math.Abs(vertical) > 0.5f;
        bool valid = horizontal <= connection.MovementCredit &&
            vertical <= connection.UpCredit && -vertical <= connection.DownCredit &&
            (swimming || next.Y <= connection.GroundHeight + 1.9f) &&
            transform.RotationX >= -MathF.PI / 2 && transform.RotationX <= MathF.PI / 2 &&
            (!bigMove || (
            geometry.PathClear(old, new Vector3(next.X, old.Y, old.Z)) &&
            geometry.PathClear(new Vector3(next.X, old.Y, old.Z), new Vector3(next.X, old.Y, next.Z)) &&
            geometry.PathClear(new Vector3(next.X, old.Y, next.Z), next)));
        if (!valid)
        {
            Console.WriteLine($"Rejected movement from {connection.Player.Username}.");
            connection.AwaitingCorrection = true;
            connection.CorrectionId++;
            Send(connection, new(6, new MovementCorrectionData
            {
                Id = connection.CorrectionId, Transform = connection.Transform
            }.Serialize()));
            return false;
        }
        connection.MovementCredit -= horizontal;
        if (vertical > 0) connection.UpCredit -= vertical;
        else connection.DownCredit += vertical;
        bool grounded = geometry.IsGrounded(next);
        if (grounded || swimming) connection.GroundHeight = next.Y;
        connection.FallStartY = swimming ? next.Y : Math.Max(connection.FallStartY, transform.PositionY);
        connection.Transform = transform;
        UpdatePlayerTransform(connection);
        if (Stopwatch.GetElapsedTime(connection.LastTransformSaveTicks) >= TimeSpan.FromSeconds(1))
            SaveTransform(connection);
        if (grounded) Land(connection);
        if (CrossedChunk(old, next)) RefreshVisibility();
        else RefreshMovementVisibility(connection);
        return true;
    }

    public void Land(NetworkPlayer connection)
    {
        if (!connection.HasTransform || connection.AwaitingCorrection ||
            connection.Stats.Get<int>("Health").Value <= 0 || !geometry.IsGrounded(Position(connection.Transform))) return;
        var distance = connection.FallStartY - connection.Transform.PositionY;
        connection.FallStartY = connection.Transform.PositionY;
        if (distance > 3)
            Damage(connection, (int)Math.Min(int.MaxValue, Math.Floor((double)distance - 3)));
    }

    public void Attack(NetworkPlayer attacker, int targetId)
    {
        if (!attacker.HasTransform || attacker.Stats.Get<int>("Health").Value <= 0 ||
            !attacker.VisiblePlayers.Contains(targetId) ||
            DateTime.UtcNow - attacker.LastAttackUtc < AttackCooldown) return;
        var target = Server.Players.Keys.FirstOrDefault(p => p.Id == targetId);
        if (target == null || !target.HasTransform || target.Stats.Get<int>("Health").Value <= 0) return;
        var a = attacker.Transform;
        var b = target.Transform;
        if (attacker.AwaitingCorrection) return;
        var eye = Position(a) + new Vector3(0, 1.8f, 0);
        var direction = new Vector3(-MathF.Sin(a.RotationY) * MathF.Cos(a.RotationX),
            MathF.Sin(a.RotationX), -MathF.Cos(a.RotationY) * MathF.Cos(a.RotationX));
        if (!geometry.CanHit(eye, direction, Position(b), AttackRange)) return;
        attacker.LastAttackUtc = DateTime.UtcNow;
        Damage(target, AttackDamage);
    }

    public bool Combat(NetworkPlayer attacker, byte action, int slot, int targetId, InventoryService inventory, int? predictionId = null)
    {
        if (attacker.Player == null || !attacker.HasTransform || attacker.AwaitingCorrection ||
            attacker.Stats.Get<int>("Health").Value <= 0 || slot < 0 || slot >= 10 || targetId < 0 ||
            DateTime.UtcNow - attacker.LastAttackUtc < AttackCooldown) return false;
        if (action != CombatProtocol.Melee && action != CombatProtocol.Shoot && action != CombatProtocol.Heal) return false;
        var held = inventory.GetSlot(attacker, slot);
        if (action == CombatProtocol.Shoot && held?.ItemId != CombatProtocol.Bow) return false;
        if (action == CombatProtocol.Heal && held != null) return false;

        var target = Server.Players.Keys.FirstOrDefault(player => player.Id == targetId && player != attacker &&
            player.Connected && player.HasTransform && player.Stats.Get<int>("Health").Value > 0);
        bool hit = target != null && attacker.VisiblePlayers.Contains(targetId) && CanTarget(attacker, target,
            action == CombatProtocol.Shoot ? CombatProtocol.BowRange : CombatProtocol.MeleeRange);
        if (action != CombatProtocol.Shoot && !hit) return false;
        if (action == CombatProtocol.Melee && held?.ItemId == CombatProtocol.Sword &&
            !inventory.TryWearItem(attacker, slot, held)) return false;
        if (action == CombatProtocol.Shoot)
        {
            if (!inventory.ConsumeOne(attacker, CombatProtocol.Arrow)) return false;
            NotifyInventoryChanged(attacker);
        }
        attacker.LastAttackUtc = DateTime.UtcNow;
        if (action == CombatProtocol.Shoot)
        {
            if (predictionId.HasValue) BroadcastPredictedArrow(attacker, hit ? target!.Id : 0, predictionId.Value);
            else BroadcastArrow(attacker, hit ? target!.Id : 0);
        }
        if (!hit) return true;
        if (action == CombatProtocol.Heal)
        {
            var health = target!.Stats.Get<int>("Health");
            int previous = health.Value;
            health.Value = Math.Min(target.Stats.Get<int>("MaxHealth").Value, health.Value + HealAmount);
            SaveTransform(target);
            SendHealth(target);
            string message = health.Value == previous ? $"{target.Player!.Username} already has full health." :
                $"Healed {target.Player!.Username} for {health.Value - previous} health.";
            Send(attacker, new(ChatProtocol.ServerMessage, Encoding.UTF8.GetBytes(message)));
        }
        else Damage(target!, action == CombatProtocol.Shoot ? ArrowDamage :
            held?.ItemId == CombatProtocol.Sword ? SwordDamage : AttackDamage);
        return true;
    }

    private static void BroadcastArrow(NetworkPlayer attacker, int targetId)
        => SendArrow(attacker, targetId, null);

    private static void BroadcastPredictedArrow(NetworkPlayer attacker, int targetId, int predictionId)
        => SendArrow(attacker, targetId, predictionId);

    private static void SendArrow(NetworkPlayer attacker, int targetId, int? predictionId)
    {
        var transform = attacker.Transform;
        var direction = new Vector3(-MathF.Sin(transform.RotationY) * MathF.Cos(transform.RotationX),
            MathF.Sin(transform.RotationX), -MathF.Cos(transform.RotationY) * MathF.Cos(transform.RotationX));
        var shot = new ArrowShotData
        {
            ShooterId = attacker.Id, TargetId = targetId,
            OriginX = transform.PositionX, OriginY = transform.PositionY + 1.8f, OriginZ = transform.PositionZ,
            DirectionX = direction.X, DirectionY = direction.Y, DirectionZ = direction.Z
        };
        var packet = new NetworkPacket(CombatProtocol.ArrowEvent, shot.Serialize());
        foreach (var observer in Server.Players.Keys.Where(player => player.Player != null && player.Connected &&
                     (player == attacker || player.VisiblePlayers.Contains(attacker.Id))))
        {
            if (observer == attacker && predictionId.HasValue)
            {
                var response = new byte[5 + packet.Data.Length];
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(response, predictionId.Value);
                response[4] = 1;
                packet.Data.CopyTo(response, 5);
                Send(observer, new(CombatProtocol.ShotResultCode, response));
            }
            else Send(observer, packet);
        }
    }

    private bool CanTarget(NetworkPlayer attacker, NetworkPlayer target, float range)
    {
        var transform = attacker.Transform;
        var eye = Position(transform) + new Vector3(0, 1.8f, 0);
        var direction = new Vector3(-MathF.Sin(transform.RotationY) * MathF.Cos(transform.RotationX),
            MathF.Sin(transform.RotationX), -MathF.Cos(transform.RotationY) * MathF.Cos(transform.RotationX));
        return geometry.CanHit(eye, direction, Position(target.Transform), range);
    }

    public void Respawn(NetworkPlayer connection)
    {
        if (connection.Player == null || connection.Stats.Get<int>("Health").Value > 0) return;
        connection.Transform = new PlayerTransformData { PositionY = 1 };
        connection.FallStartY = 1;
        connection.HasTransform = true;
        connection.Stats.Get<int>("Health").Value = connection.Stats.Get<int>("MaxHealth").Value;
        connection.AwaitingCorrection = false;
        ResetMovement(connection);
        SaveTransform(connection);
        Send(connection, new(5, connection.Transform.Serialize()));
        SendHealth(connection);
        RefreshVisibility();
    }

    public void RefreshVisibility()
    {
        var players = Server.Players.Keys.Where(p => p.Player != null && p.HasTransform &&
            p.Stats.Get<int>("Health").Value > 0 && p.Connected).ToArray();
        var onlineIds = Server.Players.Keys.Where(p => p.Player != null && p.Connected)
            .Select(p => p.Player!.Id).ToHashSet();
        using var ctx = dbFactory.CreateDbContext();
        var sleepers = ctx.Players.Where(p => p.Health > 0).ToArray()
            .Where(p => !onlineIds.Contains(p.Id)).Select(p => new SleepingPlayerData
            {
                Id = p.Id,
                Username = p.Username,
                Transform = new PlayerTransformData
                {
                    PositionX = (float)p.PositionX, PositionY = (float)p.PositionY,
                    PositionZ = (float)p.PositionZ, RotationX = (float)p.RotationX,
                    RotationY = (float)p.RotationY
                }
            }).ToArray();
        foreach (var observer in Server.Players.Keys.Where(p => p.Player != null && p.Connected))
        {
            var visibleSleepers = sleepers.Where(p => p.Id != observer.Player!.Id && observer.HasTransform &&
                observer.Stats.Get<int>("Health").Value > 0 && InRange(observer.Transform, p.Transform, observer.RenderDistance)).ToArray();
            var sleeperIds = visibleSleepers.Select(p => p.Id).ToHashSet();
            foreach (var old in observer.VisibleSleepers.Except(sleeperIds).ToArray())
                Send(observer, new(SleepingPlayerProtocol.Removal, new SleepingPlayerIdData { Id = old }.Serialize()));
            foreach (var sleeper in visibleSleepers.Where(p => !observer.VisibleSleepers.Contains(p.Id)))
                Send(observer, new(SleepingPlayerProtocol.State, sleeper.Serialize()));
            observer.VisibleSleepers.Clear();
            observer.VisibleSleepers.UnionWith(sleeperIds);
            var visible = players.Where(p => p != observer && observer.HasTransform &&
                observer.Stats.Get<int>("Health").Value > 0 && InRange(observer.Transform, p.Transform, observer.RenderDistance))
                .ToArray();
            var ids = visible.Select(p => p.Id).ToHashSet();
            foreach (var old in observer.VisiblePlayers.Except(ids).ToArray())
                Send(observer, new(3, new PlayerIdData { Id = old }.Serialize()));
            foreach (var player in visible)
                SendPlayerState(observer, player);
            observer.VisiblePlayers.Clear();
            observer.VisiblePlayers.UnionWith(ids);
        }
    }

    /// <summary>
    /// Establish visibility for a freshly-logged-in player without re-broadcasting the whole
    /// world. Existing players' mutual visibility is already current, so only the newcomer's
    /// relationships must be created: it receives a snapshot of what it can see, and each
    /// existing player that can see it receives the newcomer. This is O(neighbors) per login
    /// instead of the O(players squared) full <see cref="RefreshVisibility"/> sweep, which was
    /// the quadratic login broadcast storm that overflowed the bounded send channel and tripped
    /// the write timeout under concurrent-join load.
    /// </summary>
    private void AnnounceNewPlayer(NetworkPlayer newcomer)
    {
        if (newcomer.Player == null || !newcomer.HasTransform) return;

        var online = Server.Players.Keys
            .Where(p => p.Player != null && p.HasTransform && p.Stats.Get<int>("Health").Value > 0 &&
                        p.Connected && p != newcomer)
            .ToArray();

        // 1) The newcomer sees the existing players within its render distance.
        foreach (var p in online.Where(p => InRange(newcomer.Transform, p.Transform, newcomer.RenderDistance)))
        {
            SendPlayerState(newcomer, p);
            newcomer.VisiblePlayers.Add(p.Id);
        }

        // 2) Existing players that can see the newcomer receive the newcomer.
        foreach (var observer in online.Where(p => InRange(p.Transform, newcomer.Transform, p.RenderDistance)))
        {
            SendPlayerState(observer, newcomer);
            observer.VisiblePlayers.Add(newcomer.Id);
        }

        // 3) The newcomer also sees the offline (sleeping) players within its render distance.
        var onlineIds = Server.Players.Keys.Where(p => p.Player != null && p.Connected)
            .Select(p => p.Player!.Id).ToHashSet();
        using var ctx = dbFactory.CreateDbContext();
        foreach (var sleeper in ctx.Players.Where(p => p.Health > 0).ToArray()
                 .Where(p => !onlineIds.Contains(p.Id) && p.Id != newcomer.Player.Id &&
                            InRange(newcomer.Transform,
                                new PlayerTransformData { PositionX = (float)p.PositionX, PositionY = (float)p.PositionY,
                                                          PositionZ = (float)p.PositionZ, RotationX = (float)p.RotationX,
                                                          RotationY = (float)p.RotationY },
                                newcomer.RenderDistance)))
        {
            Send(newcomer, new(SleepingPlayerProtocol.State, new SleepingPlayerData
            {
                Id = sleeper.Id, Username = sleeper.Username,
                Transform = new PlayerTransformData { PositionX = (float)sleeper.PositionX, PositionY = (float)sleeper.PositionY,
                                                      PositionZ = (float)sleeper.PositionZ, RotationX = (float)sleeper.RotationX,
                                                      RotationY = (float)sleeper.RotationY }
            }.Serialize()));
            newcomer.VisibleSleepers.Add(sleeper.Id);
        }
    }

    private static void RefreshMovementVisibility(NetworkPlayer moved)
    {
        var activePlayers = Server.Players.Keys.Where(player => player.Player != null && player.HasTransform &&
            player.Stats.Get<int>("Health").Value > 0 && player.Connected).ToArray();

        var movedVisible = activePlayers.Where(player => player != moved &&
            InRange(moved.Transform, player.Transform, moved.RenderDistance)).ToDictionary(player => player.Id);
        foreach (int oldId in moved.VisiblePlayers.Except(movedVisible.Keys).ToArray())
        {
            Send(moved, new(3, new PlayerIdData { Id = oldId }.Serialize()));
            moved.VisiblePlayers.Remove(oldId);
        }
        foreach (var player in movedVisible.Values.Where(player => !moved.VisiblePlayers.Contains(player.Id)))
        {
            SendPlayerState(moved, player);
            moved.VisiblePlayers.Add(player.Id);
        }

        foreach (var observer in activePlayers)
        {
            if (observer == moved) continue;
            bool shouldSee = InRange(observer.Transform, moved.Transform, observer.RenderDistance);
            bool currentlySees = observer.VisiblePlayers.Contains(moved.Id);
            if (shouldSee && !currentlySees)
            {
                SendPlayerState(observer, moved);
                observer.VisiblePlayers.Add(moved.Id);
            }
            else if (shouldSee)
                SendPlayerStateThrottled(observer, moved);
            else if (currentlySees)
            {
                Send(observer, new(3, new PlayerIdData { Id = moved.Id }.Serialize()));
                observer.VisiblePlayers.Remove(moved.Id);
            }
        }
    }

    public void UpdateRenderDistance(NetworkPlayer observer, int distance)
    {
        observer.RenderDistance = Math.Clamp(distance, WorldSettings.MinRenderDistance, WorldSettings.MaxRenderDistance);
        RefreshVisibility();
    }

    public void Teleport(NetworkPlayer player, Vector3 position)
    {
        if (player.Player == null || !player.HasTransform) return;
        player.Transform.PositionX = position.X;
        player.Transform.PositionY = position.Y;
        player.Transform.PositionZ = position.Z;
        player.AwaitingCorrection = true;
        player.CorrectionId++;
        ResetMovement(player);
        SaveTransform(player);
        Send(player, new(6, new MovementCorrectionData { Id = player.CorrectionId, Transform = player.Transform }.Serialize()));
        RefreshVisibility();
    }

    public void SavePlayerState(NetworkPlayer player)
    {
        if (player.Player != null && player.DbContext != null)
            SaveTransform(player);
    }

    public bool UpdateSelectedHotbarSlot(NetworkPlayer player, byte slot)
    {
        if (player.Player == null || !player.Connected || slot >= 10) return false;
        player.SelectedHotbarSlot = slot;
        NotifyInventoryChanged(player);
        return true;
    }

    public bool HandleSelectedHotbarPacket(NetworkPlayer player, NetworkPacket packet)
    {
        if (packet.Code != PlayerVisualProtocol.SelectHotbarSlot) return false;
        if (packet.Data.Length == 1) UpdateSelectedHotbarSlot(player, packet.Data[0]);
        return true;
    }

    public void NotifyInventoryChanged(NetworkPlayer player)
    {
        if (player.Player == null) return;
        player.HeldItemId = Server.Inventory.GetSlot(player, player.SelectedHotbarSlot)?.ItemId ?? "";
        foreach (var observer in Server.Players.Keys.Where(observer => observer.Connected &&
                     observer.VisiblePlayers.Contains(player.Id)))
            SendPlayerState(observer, player);
    }

    private static void SendPlayerState(NetworkPlayer observer, NetworkPlayer player) =>
        Send(observer, new(2, new PlayerStateData
        {
            Id = player.Id,
            Username = player.Player!.Username,
            Transform = player.Transform,
            HeldItemId = player.HeldItemId
        }.Serialize()));

    /// <summary>
    /// Like <see cref="SendPlayerState"/>, but at most ~10 sends/s per observer: repeated
    /// movement updates of an already visible player are throttled, while a freshly visible
    /// player is always delivered immediately.
    /// </summary>
    private static void SendPlayerStateThrottled(NetworkPlayer observer, NetworkPlayer player)
    {
        if (observer.VisiblePlayers.Contains(player.Id) &&
            Stopwatch.GetElapsedTime(observer.LastStateBroadcastTicks).TotalMilliseconds < 100f)
            return;
        observer.LastStateBroadcastTicks = Stopwatch.GetTimestamp();
        SendPlayerState(observer, player);
    }

    private static bool InRange(PlayerTransformData a, PlayerTransformData b, int distance) =>
        Math.Abs(Math.Floor((double)a.PositionX / WorldSettings.ChunkSize) - Math.Floor((double)b.PositionX / WorldSettings.ChunkSize)) <= distance &&
        Math.Abs(Math.Floor((double)a.PositionY / WorldSettings.ChunkSize) - Math.Floor((double)b.PositionY / WorldSettings.ChunkSize)) <= distance &&
        Math.Abs(Math.Floor((double)a.PositionZ / WorldSettings.ChunkSize) - Math.Floor((double)b.PositionZ / WorldSettings.ChunkSize)) <= distance;

    public void Damage(NetworkPlayer player, int amount)
    {
        var health = player.Stats.Get<int>("Health");
        if (player.Player == null || amount <= 0 || health.Value <= 0) return;
        health.Value = Math.Max(0, health.Value - amount);
        SaveTransform(player);
        SendHealth(player);
        foreach (var observer in Server.Players.Keys.Where(observer => observer.Connected &&
                     (observer == player || observer.VisiblePlayers.Contains(player.Id))))
            Send(observer, new(PlayerVisualProtocol.HitEvent,
                new PlayerIdData { Id = observer == player ? 0 : player.Id }.Serialize()));
        if (health.Value == 0) RefreshVisibility();
    }

    private static void SendHealth(NetworkPlayer player) =>
        Send(player, new(4, new PlayerHealthData
        {
            Health = player.Stats.Get<int>("Health").Value,
            MaxHealth = player.Stats.Get<int>("MaxHealth").Value
        }.Serialize()));

    private static void Send(NetworkPlayer player, NetworkPacket packet)
    {
        // Dead connection: the writer already closed the socket, so every further send would be
        // wasted work (and the broadcast loops skip such players anyway).
        if (player.WriteFailed) return;
        // Route through the per-connection writer: enqueues and returns immediately, so the
        // reader/logic thread is never blocked by a slow or dead client. Failures are handled once
        // (fast-fail + close) inside NetworkPlayer, so there is nothing to catch or log here.
        player.Send(packet);
    }

    private void SaveTransform(NetworkPlayer connection)
    {
        var ctx = connection.DbContext
            ?? throw new InvalidOperationException("Player database context is not initialized.");
        var player = connection.Player
            ?? throw new InvalidOperationException("Player is not logged in.");
        UpdatePlayerTransform(connection);
        ctx.SaveChanges();
        connection.LastTransformSaveTicks = Stopwatch.GetTimestamp();
    }

    private static void UpdatePlayerTransform(NetworkPlayer connection)
    {
        var player = connection.Player
            ?? throw new InvalidOperationException("Player is not logged in.");
        var t = connection.Transform;
        player.PositionX = t.PositionX;
        player.PositionY = t.PositionY;
        player.PositionZ = t.PositionZ;
        player.RotationX = t.RotationX;
        player.RotationY = t.RotationY;
        player.Health = connection.Stats.Get<int>("Health").Value;
    }

    public void AcknowledgeCorrection(NetworkPlayer connection, int id)
    {
        if (!connection.AwaitingCorrection || id != connection.CorrectionId) return;
        connection.AwaitingCorrection = false;
        connection.LastMovementTicks = Stopwatch.GetTimestamp();
    }

    private static Vector3 Position(PlayerTransformData transform) =>
        new(transform.PositionX, transform.PositionY, transform.PositionZ);

    private static bool CrossedChunk(Vector3 from, Vector3 to)
    {
        int size = WorldSettings.ChunkSize;
        return Math.Floor(from.X / size) != Math.Floor(to.X / size) ||
            Math.Floor(from.Y / size) != Math.Floor(to.Y / size) ||
            Math.Floor(from.Z / size) != Math.Floor(to.Z / size);
    }

    private static void ResetMovement(NetworkPlayer connection)
    {
        connection.LastMovementTicks = Stopwatch.GetTimestamp();
        connection.MovementCredit = 0.75;
        connection.UpCredit = 0.5;
        connection.DownCredit = 0.5;
        connection.GroundHeight = connection.Transform.PositionY;
        connection.FallStartY = connection.Transform.PositionY;
    }
}
