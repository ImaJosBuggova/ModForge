using System.Data.Common;
using System.Numerics;
using Microsoft.EntityFrameworkCore;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server.Model;

namespace ModForge.Server;

public sealed class ItemDropService
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan PickupDelay = TimeSpan.FromSeconds(1);
    private readonly DbFactory dbFactory;
    private readonly InventoryService inventory;
    private readonly WorldGeometry geometry;
    private readonly Func<DateTimeOffset> clock;
    private readonly Dictionary<long, (ItemDropStateData state, long created)> drops = new();
    private readonly Dictionary<NetworkPlayer, HashSet<long>> visible = new();
    private readonly Dictionary<long, float> verticalSpeed = new();
    private Timer? timer;

    public ItemDropService(DbFactory dbFactory, InventoryService inventory, WorldGeometry geometry, Func<DateTimeOffset>? clock = null)
    {
        this.dbFactory = dbFactory;
        this.inventory = inventory;
        this.geometry = geometry;
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
        using var context = dbFactory.CreateDbContext();
        using var connection = context.Database.GetDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS WorldItemDrops (
                Id INTEGER PRIMARY KEY AUTOINCREMENT, ItemId TEXT NOT NULL, Count INTEGER NOT NULL,
                Durability INTEGER NOT NULL, X REAL NOT NULL, Y REAL NOT NULL, Z REAL NOT NULL,
                Created INTEGER NOT NULL
            )
            """;
        command.ExecuteNonQuery();
        command.CommandText = "DELETE FROM WorldItemDrops WHERE Created <= $expired";
        Add(command, "$expired", this.clock().Subtract(Lifetime).ToUnixTimeMilliseconds());
        command.ExecuteNonQuery();
        command.Parameters.Clear();
        command.CommandText = "SELECT Id, ItemId, Count, Durability, X, Y, Z, Created FROM WorldItemDrops ORDER BY Id";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var state = new ItemDropStateData { Id = reader.GetInt64(0), ItemId = reader.GetString(1),
                Count = reader.GetInt32(2), Durability = reader.GetInt32(3), PositionX = (float)reader.GetDouble(4),
                PositionY = (float)reader.GetDouble(5), PositionZ = (float)reader.GetDouble(6) };
            if (!Valid(state))
                throw new InvalidOperationException($"Invalid persisted dropped item {state.Id}.");
            drops[state.Id] = (state, reader.GetInt64(7));
        }
    }

    // Called with the block transaction so a mined block and its drops survive or roll back together.
    public List<(ItemDropStateData state, long created)> Insert(DbConnection connection, DbTransaction transaction,
        Vector3 position, IEnumerable<InventorySlot> items)
    {
        long created = clock().ToUnixTimeMilliseconds();
        var result = new List<(ItemDropStateData, long)>();
        foreach (var item in items)
        {
            if (!InventoryProtocol.IsValidItem(item))
                throw new InvalidOperationException($"Invalid dropped item '{item.ItemId}'.");
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO WorldItemDrops (ItemId, Count, Durability, X, Y, Z, Created)
                VALUES ($item, $count, $durability, $x, $y, $z, $created); SELECT last_insert_rowid();
                """;
            Add(command, "$item", item.ItemId); Add(command, "$count", item.Count);
            Add(command, "$durability", item.Durability ?? 0);
            Add(command, "$x", position.X); Add(command, "$y", position.Y); Add(command, "$z", position.Z);
            Add(command, "$created", created);
            result.Add((new ItemDropStateData { Id = Convert.ToInt64(command.ExecuteScalar()), ItemId = item.ItemId,
                Count = item.Count, Durability = item.Durability ?? 0,
                PositionX = position.X, PositionY = position.Y, PositionZ = position.Z }, created));
        }
        return result;
    }

    public void Publish(IEnumerable<(ItemDropStateData state, long created)> items)
    {
        lock (Server.SyncRoot)
        {
            foreach (var item in items) drops[item.state.Id] = item;
            RefreshAll();
        }
    }

    public void Start() => timer ??= new Timer(_ =>
    {
        try { Tick(); }
        catch (Exception exception) { Console.Error.WriteLine($"Item drop tick failed: {exception.Message}"); }
    }, null, TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(250));

    public void Stop() { timer?.Dispose(); timer = null; }

    public void Tick()
    {
        lock (Server.SyncRoot)
        {
            long now = clock().ToUnixTimeMilliseconds();
            foreach (var (id, drop) in drops.ToArray())
            {
                if (now - drop.created >= Lifetime.TotalMilliseconds)
                {
                    using var context = dbFactory.CreateDbContext();
                    using var connection = context.Database.GetDbConnection();
                    connection.Open();
                    using var command = connection.CreateCommand();
                    command.CommandText = "DELETE FROM WorldItemDrops WHERE Id = $id";
                    Add(command, "$id", id);
                    command.ExecuteNonQuery();
                    drops.Remove(id);
                    verticalSpeed.Remove(id);
                    continue;
                }
                MoveDown(drop.state);
                if (now - drop.created < PickupDelay.TotalMilliseconds) continue;
                foreach (var player in Server.Players.Keys)
                {
                    if (!CanCollect(player, drop.state)) continue;
                    var item = new InventorySlot(drop.state.ItemId, drop.state.Count,
                        drop.state.Durability == 0 ? null : drop.state.Durability);
                    if (!inventory.CollectDrop(player.Player!.Username, item, id)) continue;
                    drops.Remove(id);
                    verticalSpeed.Remove(id);
                    break;
                }
            }
            RefreshAll();
        }
    }

    private void MoveDown(ItemDropStateData state)
    {
        const float dt = 0.25f, half = 0.12f;
        float velocity = Math.Max(-16f, verticalSpeed.GetValueOrDefault(state.Id) - 20f * dt);
        float remaining = -velocity * dt;
        float original = state.PositionY;
        float nextY = original;
        while (remaining > 0)
        {
            float step = Math.Min(0.1f, remaining);
            var center = new Vector3(state.PositionX, nextY - step, state.PositionZ);
            if (geometry.CollidesBox(center - new Vector3(half), center + new Vector3(half)))
            {
                velocity = 0;
                break;
            }
            nextY -= step;
            remaining -= step;
        }
        verticalSpeed[state.Id] = velocity;
        if (nextY == original) return;
        using var context = dbFactory.CreateDbContext();
        using var connection = context.Database.GetDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE WorldItemDrops SET Y = $y WHERE Id = $id";
        Add(command, "$y", nextY);
        Add(command, "$id", state.Id);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException($"Dropped item {state.Id} was not persisted.");
        state.PositionY = nextY;
        foreach (var (observer, seen) in visible)
            if (seen.Contains(state.Id)) Send(observer, new(ItemDropProtocol.State, state.Serialize()));
    }

    public void RefreshAll()
    {
        lock (Server.SyncRoot)
            foreach (var observer in Server.Players.Keys) RefreshObserver(observer);
    }

    public void RefreshObserver(NetworkPlayer observer)
    {
        lock (Server.SyncRoot)
        {
            if (!observer.Connected || observer.Player == null) { visible.Remove(observer); return; }
            if (!visible.TryGetValue(observer, out var previous)) visible.Add(observer, previous = new());
            int radius = Math.Clamp(observer.RenderDistance, WorldSettings.MinProtocolDistance, WorldSettings.MaxRenderDistance);
            var current = observer.HasTransform && observer.Stats.Get<int>("Health").Value > 0
                ? drops.Values.Where(drop => InRange(observer.Transform, drop.state, radius)).ToDictionary(drop => drop.state.Id)
                : new Dictionary<long, (ItemDropStateData state, long created)>();
            foreach (long id in previous.Except(current.Keys).ToArray())
                if (Send(observer, new(ItemDropProtocol.Removal, new ItemDropRemovalData { Id = id }.Serialize()))) previous.Remove(id);
            foreach (var drop in current.Values.Where(drop => !previous.Contains(drop.state.Id)))
                if (Send(observer, new(ItemDropProtocol.State, drop.state.Serialize()))) previous.Add(drop.state.Id);
        }
    }

    public void ForgetObserver(NetworkPlayer observer) { lock (Server.SyncRoot) visible.Remove(observer); }

    private static bool CanCollect(NetworkPlayer player, ItemDropStateData drop)
    {
        if (!player.Connected || player.Player == null || !player.HasTransform || player.AwaitingCorrection ||
            player.Stats.Get<int>("Health").Value <= 0) return false;
        var position = new Vector3(player.Transform.PositionX, player.Transform.PositionY + 0.9f, player.Transform.PositionZ);
        return Vector3.DistanceSquared(position, new(drop.PositionX, drop.PositionY, drop.PositionZ)) <= 2.25f;
    }

    private static bool InRange(PlayerTransformData player, ItemDropStateData drop, int radius) =>
        Math.Abs(Math.Floor(player.PositionX / (double)WorldSettings.ChunkSize) - Math.Floor(drop.PositionX / (double)WorldSettings.ChunkSize)) <= radius &&
        Math.Abs(Math.Floor(player.PositionY / (double)WorldSettings.ChunkSize) - Math.Floor(drop.PositionY / (double)WorldSettings.ChunkSize)) <= radius &&
        Math.Abs(Math.Floor(player.PositionZ / (double)WorldSettings.ChunkSize) - Math.Floor(drop.PositionZ / (double)WorldSettings.ChunkSize)) <= radius;

    private static bool Valid(ItemDropStateData state) => state.Id > 0 && state.Durability >= 0 &&
        InventoryProtocol.IsValidItem(new(state.ItemId, state.Count, state.Durability == 0 ? null : state.Durability)) &&
        float.IsFinite(state.PositionX) && float.IsFinite(state.PositionY) && float.IsFinite(state.PositionZ) &&
        Math.Abs(state.PositionX) <= EntityProtocol.WorldLimit && Math.Abs(state.PositionY) <= EntityProtocol.WorldLimit &&
        Math.Abs(state.PositionZ) <= EntityProtocol.WorldLimit;

    private static bool Send(NetworkPlayer player, NetworkPacket packet)
    {
        try { player.Stream.SendPacket(packet); return true; }
        catch (IOException) { return false; }
        catch (ObjectDisposedException) { return false; }
    }

    private static void Add(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
