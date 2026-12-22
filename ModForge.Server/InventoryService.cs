using System.Buffers.Binary;
using System.Data.Common;
using System.Numerics;
using Microsoft.EntityFrameworkCore;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server.Model;

namespace ModForge.Server;

public sealed class InventoryService(DbFactory dbFactory, WorldGeometry geometry, BlockRegistry? registry = null)
{
    public event Action<NetworkPlayer>? InventoryChanged;
    public ItemDropService? ItemDrops { private get; set; }
    private static readonly InventorySlot[] StarterItems =
    [
        new("base:survey", 1), new("base:clock", 1), new("base:signal", 1),
        new(CombatProtocol.Sword, 1), new(CombatProtocol.Bow, 1), new(CombatProtocol.Arrow, 20),
        new("base:dirt", 20), new("base:shovel", 1), new("base:axe", 1), new("base:pickaxe", 1)
    ];

    public void SendInitial(NetworkPlayer player)
    {
        lock (Server.SyncRoot)
        {
            if (player.Player == null) return;
            Send(player, Load(player.Player.Id, false));
        }
    }

    public bool Give(string username, InventorySlot item, bool notifyOnline = true) =>
        GiveCore(username, item, notifyOnline, null);

    internal bool CollectDrop(string username, InventorySlot item, long dropId) =>
        GiveCore(username, item, true, dropId);

    private bool GiveCore(string username, InventorySlot item, bool notifyOnline, long? dropId)
    {
        if (string.IsNullOrWhiteSpace(username) || !InventoryProtocol.IsValidItem(item)) return false;
        bool durable = registry?.TryGetDurableItem(item.ItemId, out _) == true || item.Durability != null;
        bool singleItem = durable || registry?.TryGetEquipmentKind(item.ItemId, out _) == true;
        if (registry?.TryGetDurableItem(item.ItemId, out var definition) == true &&
            item.Durability > definition.MaxDurability) return false;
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
            for (int index = 0; index < InventoryProtocol.StorageSlotCount && remaining > 0; index++)
            {
                if (singleItem || slots[index] is not { Durability: null } existing || existing.ItemId != item.ItemId || existing.Count >= InventoryProtocol.MaxStack)
                    continue;
                int added = Math.Min(remaining, InventoryProtocol.MaxStack - existing.Count);
                slots[index] = existing with { Count = existing.Count + added };
                remaining -= added;
            }
            for (int index = 0; index < InventoryProtocol.StorageSlotCount && remaining > 0; index++)
            {
                if (slots[index] != null) continue;
                int added = singleItem ? 1 : Math.Min(remaining, InventoryProtocol.MaxStack);
                int? durability = item.Durability;
                if (durability == null && registry?.TryGetDurableItem(item.ItemId, out var tool) == true)
                    durability = tool.MaxDurability;
                slots[index] = new InventorySlot(item.ItemId, added, durability);
                remaining -= added;
            }
            if (remaining > 0) return false;
            if (dropId.HasValue)
            {
                using var remove = Command(connection, transaction, "DELETE FROM WorldItemDrops WHERE Id = @id");
                Add(remove, "@id", dropId.Value);
                if (remove.ExecuteNonQuery() != 1) return false;
            }
            using (var delete = Command(connection, transaction, "DELETE FROM InventorySlots WHERE PlayerId = @player"))
            {
                Add(delete, "@player", playerId);
                delete.ExecuteNonQuery();
            }
            for (int index = 0; index < slots.Length; index++)
                if (slots[index] is { } slot) InsertSlot(connection, transaction, playerId, index, slot);
            transaction.Commit();
            var online = Server.Players.Keys.FirstOrDefault(player => player.Player?.Id == playerId && player.Connected);
            if (notifyOnline && online != null) Send(online, Load(playerId, false));
            return true;
        }
    }

    public bool SetSlot(int playerId, int slot, InventorySlot? item)
    {
        if (playerId <= 0 || slot < 0 || slot >= InventoryProtocol.SlotCount ||
            (item != null && !InventoryProtocol.IsValidItem(item))) return false;
        if (item != null && registry?.TryGetDurableItem(item.ItemId, out var definition) == true)
        {
            if (item.Count != 1 || item.Durability > definition.MaxDurability) return false;
            item = item with { Durability = item.Durability ?? definition.MaxDurability };
        }
        if (item != null && item.Count != 1 && registry?.TryGetEquipmentKind(item.ItemId, out _) == true) return false;
        if (!FitsSlot(slot, item)) return false;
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
            int playerId = player.Player.Id;
            using var context = dbFactory.CreateDbContext();
            var connection = context.Database.GetDbConnection();
            connection.Open();
            using var transaction = connection.BeginTransaction();
            EnsureInitialized(connection, transaction, playerId);
            var slots = ReadSlots(connection, transaction, playerId);
            int index = Array.FindIndex(slots, slot => slot?.ItemId == itemId);
            if (index < 0) return false;
            var item = slots[index]!;
            using (var command = Command(connection, transaction, item.Count == 1
                ? "DELETE FROM InventorySlots WHERE PlayerId = @player AND Slot = @slot"
                : "UPDATE InventorySlots SET Count = Count - 1 WHERE PlayerId = @player AND Slot = @slot"))
            {
                Add(command, "@player", playerId);
                Add(command, "@slot", index);
                if (command.ExecuteNonQuery() != 1)
                    throw new InvalidOperationException("The consumed inventory slot no longer exists.");
            }
            slots[index] = item.Count == 1 ? null : item with { Count = item.Count - 1 };
            transaction.Commit();
            Send(player, new InventoryState(playerId, false, slots));
            return true;
        }
    }

    public bool CanCraft(NetworkPlayer player, RecipeDefinition recipe)
    {
        if (player.Player == null || !CraftingProtocol.IsValid(recipe)) return false;
        lock (Server.SyncRoot)
            return ApplyRecipe(Load(player.Player.Id, false).Slots, recipe);
    }

    public bool TryCraft(NetworkPlayer player, RecipeDefinition recipe)
    {
        if (player.Player == null || !CraftingProtocol.IsValid(recipe)) return false;
        lock (Server.SyncRoot)
        {
            using var context = dbFactory.CreateDbContext();
            var connection = context.Database.GetDbConnection();
            connection.Open();
            using var transaction = connection.BeginTransaction();
            EnsureInitialized(connection, transaction, player.Player.Id);
            var slots = ReadSlots(connection, transaction, player.Player.Id);
            if (!ApplyRecipe(slots, recipe)) return false;
            using (var delete = Command(connection, transaction, "DELETE FROM InventorySlots WHERE PlayerId = @player"))
            {
                Add(delete, "@player", player.Player.Id);
                delete.ExecuteNonQuery();
            }
            for (int index = 0; index < slots.Length; index++)
                if (slots[index] is { } slot) InsertSlot(connection, transaction, player.Player.Id, index, slot);
            transaction.Commit();
            Send(player, new InventoryState(player.Player.Id, false, slots));
            return true;
        }
    }

    private bool ApplyRecipe(InventorySlot?[] slots, RecipeDefinition recipe)
    {
        if (!CraftingProtocol.HasIngredients(recipe, slots)) return false;
        foreach (var ingredient in recipe.Ingredients)
        {
            int remaining = ingredient.Count;
            for (int index = 0; index < InventoryProtocol.StorageSlotCount && remaining > 0; index++)
            {
                if (slots[index] is not { Durability: null } slot || slot.ItemId != ingredient.ItemId) continue;
                int used = Math.Min(remaining, slot.Count);
                slots[index] = slot.Count == used ? null : slot with { Count = slot.Count - used };
                remaining -= used;
            }
        }

        ModDurableItem? tool = null;
        bool durable = registry?.TryGetDurableItem(recipe.OutputItemId, out tool) == true;
        int? durability = durable ? tool!.MaxDurability : null;
        bool singleItem = durable || registry?.TryGetEquipmentKind(recipe.OutputItemId, out _) == true;
        int output = recipe.OutputCount;
        for (int index = 0; index < InventoryProtocol.StorageSlotCount && output > 0; index++)
        {
            if (singleItem || slots[index] is not { Durability: null } slot ||
                slot.ItemId != recipe.OutputItemId || slot.Count >= InventoryProtocol.MaxStack) continue;
            int added = Math.Min(output, InventoryProtocol.MaxStack - slot.Count);
            slots[index] = slot with { Count = slot.Count + added };
            output -= added;
        }
        for (int index = 0; index < InventoryProtocol.StorageSlotCount && output > 0; index++)
        {
            if (slots[index] != null) continue;
            int added = singleItem ? 1 : Math.Min(output, InventoryProtocol.MaxStack);
            slots[index] = new InventorySlot(recipe.OutputItemId, added, durability);
            output -= added;
        }
        return output == 0;
    }

    public bool TryWearItem(NetworkPlayer player, int slot, InventorySlot expected)
    {
        if (player.Player == null || expected == null || slot < 0 || slot >= InventoryProtocol.SlotCount) return false;
        lock (Server.SyncRoot)
        {
            var current = Load(player.Player.Id, false).Slots[slot];
            if (current != expected) return false;
            if (current.Durability is not int durability)
                return registry?.TryGetDurableItem(expected.ItemId, out _) != true;
            if (registry?.TryGetDurableItem(expected.ItemId, out var definition) == true &&
                durability > definition.MaxDurability) return false;
            return SetSlot(player.Player.Id, slot, durability == 1 ? null : current with { Durability = durability - 1 });
        }
    }

    public bool HandlePacket(NetworkPlayer player, NetworkPacket packet)
    {
        if (packet.Code != InventoryProtocol.OperationCode && packet.Code != InventoryProtocol.InspectCode &&
            packet.Code != InventoryProtocol.PredictedOperationCode) return false;
        lock (Server.SyncRoot)
        {
            if (player.Player == null || !player.Connected) return true;
            bool canInteract = player.HasTransform && !player.AwaitingCorrection &&
                player.Stats.Get<int>("Health").Value > 0;
            if (packet.Code == InventoryProtocol.PredictedOperationCode)
            {
                if (packet.Data.Length > 0 && packet.Data[0] is InventoryProtocol.Transfer or InventoryProtocol.Drop)
                {
                    if (!InventoryProtocol.TryReadPredictedTransfer(packet.Data, out int transferId, out byte from,
                        out byte to, out int count, out var transferExpected) || transferExpected!.PlayerId != player.Player.Id)
                    {
                        Console.Error.WriteLine("Invalid predicted inventory transfer.");
                        return true;
                    }
                    if (canInteract) TransferSlots(player, from, to, count, transferExpected);
                    Send(player, Load(player.Player.Id, false), transferId);
                    return true;
                }
                if (!InventoryProtocol.TryReadPredictedSwap(packet.Data, out int requestId, out byte source,
                    out byte destination, out var expected) || expected!.PlayerId != player.Player.Id)
                {
                    Console.WriteLine("Invalid predicted inventory operation.");
                    return true;
                }
                if (canInteract) SwapSlots(player.Player.Id, source, destination, expected);
                Send(player, Load(player.Player.Id, false), requestId);
                return true;
            }
            if (!canInteract) return true;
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

    private void TransferSlots(NetworkPlayer player, int source, int destination, int count, InventoryState expected)
    {
        using var context = dbFactory.CreateDbContext();
        var connection = context.Database.GetDbConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();
        int playerId = player.Player!.Id;
        EnsureInitialized(connection, transaction, playerId);
        var slots = ReadSlots(connection, transaction, playerId);
        if (slots[source] != expected.Slots[source] ||
            (destination != InventoryProtocol.Outside && slots[destination] != expected.Slots[destination])) return;
        var item = slots[source];
        if (item == null || !InventoryProtocol.ApplyTransfer(slots, source, destination, count) ||
            (destination != InventoryProtocol.Outside && !FitsSlot(destination, slots[destination]))) return;
        List<(ItemDropStateData state, long created)>? dropped = null;
        if (destination == InventoryProtocol.Outside)
        {
            if (ItemDrops == null) return;
            var transform = player.Transform;
            var position = new Vector3(transform.PositionX, transform.PositionY + 1f, transform.PositionZ);
            dropped = ItemDrops.Insert(connection, transaction, position, [item with { Count = count }]);
            if (dropped.Count != 1) throw new InvalidOperationException("Failed to create inventory drop.");
        }
        using (var delete = Command(connection, transaction,
            "DELETE FROM InventorySlots WHERE PlayerId = @player AND Slot IN (@source, @destination)"))
        {
            Add(delete, "@player", playerId);
            Add(delete, "@source", source);
            Add(delete, "@destination", destination);
            delete.ExecuteNonQuery();
        }
        if (slots[source] != null) InsertSlot(connection, transaction, playerId, source, slots[source]!);
        if (destination != InventoryProtocol.Outside && slots[destination] != null)
            InsertSlot(connection, transaction, playerId, destination, slots[destination]!);
        transaction.Commit();
        if (dropped != null) ItemDrops!.Publish(dropped);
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

    private void SwapSlots(int playerId, int source, int destination, InventoryState? expected = null)
    {
        using var context = dbFactory.CreateDbContext();
        var connection = context.Database.GetDbConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();
        EnsureInitialized(connection, transaction, playerId);
        var slots = ReadSlots(connection, transaction, playerId);
        if (source != destination && (expected == null ||
            (slots[source] == expected.Slots[source] && slots[destination] == expected.Slots[destination])) &&
            FitsSlot(destination, slots[source]) && FitsSlot(source, slots[destination]))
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

    private bool FitsSlot(int slot, InventorySlot? item)
    {
        if (item == null || InventoryProtocol.EquipmentAt(slot) is not { } kind) return true;
        return item.Count == 1 && registry?.TryGetEquipmentKind(item.ItemId, out var actual) == true && actual == kind;
    }

    private static void EnsureInitialized(DbConnection connection, DbTransaction transaction, int playerId)
    {
        using var marker = Command(connection, transaction, "INSERT OR IGNORE INTO PlayerInventories (PlayerId) VALUES (@player)");
        Add(marker, "@player", playerId);
        if (marker.ExecuteNonQuery() != 1) return;
        for (int index = 0; index < StarterItems.Length; index++)
            InsertSlot(connection, transaction, playerId, index, StarterItems[index]);
    }

    private InventorySlot?[] ReadSlots(DbConnection connection, DbTransaction transaction, int playerId)
    {
        var slots = new InventorySlot?[InventoryProtocol.SlotCount];
        using (var command = Command(connection, transaction, "SELECT Slot, ItemId, Count, Durability FROM InventorySlots WHERE PlayerId = @player"))
        {
            Add(command, "@player", playerId);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                int slot = reader.GetInt32(0);
                if (slot < 0 || slot >= slots.Length) throw new InvalidDataException("Invalid persisted inventory slot.");
                slots[slot] = new InventorySlot(reader.GetString(1), reader.GetInt32(2),
                    reader.IsDBNull(3) ? null : reader.GetInt32(3));
                if (!InventoryProtocol.IsValidItem(slots[slot]!)) throw new InvalidDataException("Invalid persisted inventory item.");
            }
        }
        // Split legacy durable/equipment stacks only when every item fits in storage.
        for (int index = 0; index < slots.Length; index++)
        {
            if (slots[index] is not { Durability: null } item) continue;
            ModDurableItem? definition = null;
            bool durable = registry?.TryGetDurableItem(item.ItemId, out definition) == true;
            bool equipment = registry?.TryGetEquipmentKind(item.ItemId, out _) == true;
            if (!durable && (!equipment || item.Count == 1)) continue;
            int[] free = Enumerable.Range(0, InventoryProtocol.StorageSlotCount).Where(i => slots[i] == null).Take(item.Count - 1).ToArray();
            if (free.Length != item.Count - 1) continue;
            int? durability = durable ? definition!.MaxDurability : null;
            slots[index] = item with { Count = 1, Durability = durability };
            using (var update = Command(connection, transaction,
                "UPDATE InventorySlots SET Count = 1, Durability = @durability WHERE PlayerId = @player AND Slot = @slot"))
            {
                Add(update, "@durability", durability ?? (object)DBNull.Value);
                Add(update, "@player", playerId);
                Add(update, "@slot", index);
                update.ExecuteNonQuery();
            }
            foreach (int empty in free)
            {
                slots[empty] = new InventorySlot(item.ItemId, 1, durability);
                InsertSlot(connection, transaction, playerId, empty, slots[empty]!);
            }
        }
        return slots;
    }

    private static void InsertSlot(DbConnection connection, DbTransaction transaction, int playerId, int slot, InventorySlot item)
    {
        using var command = Command(connection, transaction,
            "INSERT INTO InventorySlots (PlayerId, Slot, ItemId, Count, Durability) VALUES (@player, @slot, @item, @count, @durability)");
        Add(command, "@player", playerId);
        Add(command, "@slot", slot);
        Add(command, "@item", item.ItemId);
        Add(command, "@count", item.Count);
        Add(command, "@durability", (object?)item.Durability ?? DBNull.Value);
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

    private void Send(NetworkPlayer player, InventoryState state, int? requestId = null)
    {
        try
        {
            player.Stream.SendPacket(requestId is int id
                ? new NetworkPacket(InventoryProtocol.PredictedOperationCode, InventoryProtocol.PredictedResult(id, state))
                : new NetworkPacket(InventoryProtocol.StateCode, InventoryProtocol.Serialize(state)));
        }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
        if (!state.ReadOnly) InventoryChanged?.Invoke(player);
    }
}