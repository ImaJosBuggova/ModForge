using System.Buffers.Binary;
using System.Data.Common;
using System.Numerics;
using Microsoft.EntityFrameworkCore;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server.Model;

namespace ModForge.Server;

public sealed class InventoryService(DbFactory dbFactory, WorldGeometry geometry)
{
    public event Action<NetworkPlayer>? InventoryChanged;
    private static readonly InventorySlot[] StarterItems =
    [
        new("base:survey", 1), new("base:clock", 1), new("base:signal", 1),
        new(CombatProtocol.Sword, 1), new(CombatProtocol.Bow, 1), new(CombatProtocol.Arrow, 20),
        new("ModForge.Client.Mods.Base.DirtBlock", 20)
    ];

    public void SendInitial(NetworkPlayer player)
    {
        lock (Server.SyncRoot)
        {
            if (player.Player == null) return;
            Send(player, Load(player.Player.Id, false));
        }
    }

    public bool Give(string username, InventorySlot item)
    {
        if (string.IsNullOrWhiteSpace(username) || !InventoryProtocol.IsValidItem(item)) return false;
        lock (Server.SyncRoot)
        {
            using var context = dbFactory.CreateDbContext();
            int playerId = context.Players.Where(player => player.Username == username).Select(player => player.Id).FirstOrDefault();
            if (playerId == 0) return false;
            var connection = context.Database.GetDbConnection();
            connection.Open();
            using var transaction = connection.BeginTransaction();
            EnsureInitialized(connection, transaction, playerId);
            var slots = ReadSlots(connection, transaction, playerId);
            int remaining = item.Count;
            for (int index = 0; index < slots.Length && remaining > 0; index++)
            {
                if (slots[index] is not { } existing || existing.ItemId != item.ItemId || existing.Count >= InventoryProtocol.MaxStack)
                    continue;
                int added = Math.Min(remaining, InventoryProtocol.MaxStack - existing.Count);
                slots[index] = existing with { Count = existing.Count + added };
                remaining -= added;
            }
            for (int index = 0; index < slots.Length && remaining > 0; index++)
            {
                if (slots[index] != null) continue;
                int added = Math.Min(remaining, InventoryProtocol.MaxStack);
                slots[index] = new InventorySlot(item.ItemId, added);
                remaining -= added;
            }
            if (remaining > 0) return false;
            using (var delete = Command(connection, transaction, "DELETE FROM InventorySlots WHERE PlayerId = @player"))
            {
                Add(delete, "@player", playerId);
                delete.ExecuteNonQuery();
            }
            for (int index = 0; index < slots.Length; index++)
                if (slots[index] is { } slot) InsertSlot(connection, transaction, playerId, index, slot);
            transaction.Commit();
            var online = Server.Players.Keys.FirstOrDefault(player => player.Player?.Id == playerId && player.Connected);
            if (online != null) Send(online, Load(playerId, false));
            return true;
        }
    }

    public bool SetSlot(int playerId, int slot, InventorySlot? item)
    {
        if (playerId <= 0 || slot < 0 || slot >= InventoryProtocol.SlotCount ||
            (item != null && !InventoryProtocol.IsValidItem(item))) return false;
        lock (Server.SyncRoot)
        {
            using var context = dbFactory.CreateDbContext();
            if (!context.Players.Any(player => player.Id == playerId)) return false;
            var connection = context.Database.GetDbConnection();
            connection.Open();
            using var transaction = connection.BeginTransaction();
            EnsureInitialized(connection, transaction, playerId);
            using (var delete = Command(connection, transaction, "DELETE FROM InventorySlots WHERE PlayerId = @player AND Slot = @slot"))
            {
                Add(delete, "@player", playerId);
                Add(delete, "@slot", slot);
                delete.ExecuteNonQuery();
            }
            if (item != null) InsertSlot(connection, transaction, playerId, slot, item);
            transaction.Commit();
            var online = Server.Players.Keys.FirstOrDefault(player => player.Player?.Id == playerId && player.Connected);
            if (online != null) Send(online, Load(playerId, false));
            return true;
        }
    }

    public InventorySlot? GetSlot(NetworkPlayer player, int slot)
    {
        if (player.Player == null || slot < 0 || slot >= InventoryProtocol.SlotCount) return null;
        lock (Server.SyncRoot) return Load(player.Player.Id, false).Slots[slot];
    }

    public bool ConsumeOne(NetworkPlayer player, string itemId)
    {
        if (player.Player == null) return false;
        lock (Server.SyncRoot)
        {
            var slots = Load(player.Player.Id, false).Slots;
            int index = Array.FindIndex(slots, slot => slot?.ItemId == itemId);
            if (index < 0) return false;
            var item = slots[index]!;
            return SetSlot(player.Player.Id, index, item.Count == 1 ? null : item with { Count = item.Count - 1 });
        }
    }

    public bool HandlePacket(NetworkPlayer player, NetworkPacket packet)
    {
        if (packet.Code != InventoryProtocol.OperationCode && packet.Code != InventoryProtocol.InspectCode) return false;
        lock (Server.SyncRoot)
        {
            if (player.Player == null || !player.Connected || !player.HasTransform || player.AwaitingCorrection ||
                player.Stats.Get<int>("Health").Value <= 0) return true;
            if (packet.Code == InventoryProtocol.OperationCode)
            {
                if (packet.Data.Length != 3 || packet.Data[0] != InventoryProtocol.Swap ||
                    packet.Data[1] >= InventoryProtocol.SlotCount || packet.Data[2] >= InventoryProtocol.SlotCount)
                    return true;
                SwapSlots(player.Player.Id, packet.Data[1], packet.Data[2]);
                Send(player, Load(player.Player.Id, false));
            }
            else if (packet.Data.Length == sizeof(int))
            {
                int id = BinaryPrimitives.ReadInt32LittleEndian(packet.Data);
                if (CanInspect(player, id)) Send(player, Load(id, true));
            }
        }
        return true;
    }

    private bool CanInspect(NetworkPlayer observer, int id)
    {
        if (id <= 0 || id == observer.Player!.Id || !observer.VisibleSleepers.Contains(id) ||
            Server.Players.Keys.Any(other => other.Player?.Id == id && other.Connected)) return false;
        using var context = dbFactory.CreateDbContext();
        var target = context.Players.AsNoTracking().FirstOrDefault(candidate => candidate.Id == id);
        if (target == null || target.Health <= 0 ||
            !double.IsFinite(target.PositionX) || !double.IsFinite(target.PositionY) || !double.IsFinite(target.PositionZ) ||
            Math.Abs(target.PositionX) > 10_000_000 || Math.Abs(target.PositionY) > 10_000_000 || Math.Abs(target.PositionZ) > 10_000_000)
            return false;
        var transform = observer.Transform;
        var feet = new Vector3(transform.PositionX, transform.PositionY, transform.PositionZ);
        var targetFeet = new Vector3((float)target.PositionX, (float)target.PositionY, (float)target.PositionZ);
        if (!float.IsFinite(feet.X) || !float.IsFinite(feet.Y) || !float.IsFinite(feet.Z) ||
            !float.IsFinite(transform.RotationX) || !float.IsFinite(transform.RotationY)) return false;
        var eye = feet + new Vector3(0, 1.8f, 0);
        var direction = new Vector3(-MathF.Sin(transform.RotationY) * MathF.Cos(transform.RotationX),
            MathF.Sin(transform.RotationX), -MathF.Cos(transform.RotationY) * MathF.Cos(transform.RotationX));
        return geometry.CanHit(eye, direction, targetFeet, 5f);
    }

    private InventoryState Load(int playerId, bool readOnly)
    {
        using var context = dbFactory.CreateDbContext();
        var connection = context.Database.GetDbConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();
        EnsureInitialized(connection, transaction, playerId);
        var slots = ReadSlots(connection, transaction, playerId);
        transaction.Commit();
        return new InventoryState(playerId, readOnly, slots);
    }

    private void SwapSlots(int playerId, int source, int destination)
    {
        using var context = dbFactory.CreateDbContext();
        var connection = context.Database.GetDbConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();
        EnsureInitialized(connection, transaction, playerId);
        var slots = ReadSlots(connection, transaction, playerId);
        if (source != destination)
        {
            using var delete = Command(connection, transaction,
                "DELETE FROM InventorySlots WHERE PlayerId = @player AND Slot IN (@source, @destination)");
            Add(delete, "@player", playerId);
            Add(delete, "@source", source);
            Add(delete, "@destination", destination);
            delete.ExecuteNonQuery();
            if (slots[source] != null) InsertSlot(connection, transaction, playerId, destination, slots[source]!);
            if (slots[destination] != null) InsertSlot(connection, transaction, playerId, source, slots[destination]!);
        }
        transaction.Commit();
    }

    private static void EnsureInitialized(DbConnection connection, DbTransaction transaction, int playerId)
    {
        using var marker = Command(connection, transaction, "INSERT OR IGNORE INTO PlayerInventories (PlayerId) VALUES (@player)");
        Add(marker, "@player", playerId);
        if (marker.ExecuteNonQuery() != 1) return;
        for (int index = 0; index < StarterItems.Length; index++)
            InsertSlot(connection, transaction, playerId, index, StarterItems[index]);
    }

    private static InventorySlot?[] ReadSlots(DbConnection connection, DbTransaction transaction, int playerId)
    {
        var slots = new InventorySlot?[InventoryProtocol.SlotCount];
        using var command = Command(connection, transaction, "SELECT Slot, ItemId, Count FROM InventorySlots WHERE PlayerId = @player");
        Add(command, "@player", playerId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            int slot = reader.GetInt32(0);
            if (slot < 0 || slot >= slots.Length) throw new InvalidDataException("Invalid persisted inventory slot.");
            slots[slot] = new InventorySlot(reader.GetString(1), reader.GetInt32(2));
        }
        return slots;
    }

    private static void InsertSlot(DbConnection connection, DbTransaction transaction, int playerId, int slot, InventorySlot item)
    {
        using var command = Command(connection, transaction,
            "INSERT INTO InventorySlots (PlayerId, Slot, ItemId, Count) VALUES (@player, @slot, @item, @count)");
        Add(command, "@player", playerId);
        Add(command, "@slot", slot);
        Add(command, "@item", item.ItemId);
        Add(command, "@count", item.Count);
        command.ExecuteNonQuery();
    }

    private static DbCommand Command(DbConnection connection, DbTransaction transaction, string sql)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return command;
    }

    private static void Add(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private void Send(NetworkPlayer player, InventoryState state)
    {
        try { player.Stream.SendPacket(new NetworkPacket(InventoryProtocol.StateCode, InventoryProtocol.Serialize(state))); }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
        if (!state.ReadOnly) InventoryChanged?.Invoke(player);
    }
}