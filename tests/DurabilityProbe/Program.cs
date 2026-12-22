using System.Net;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server;
using ModForge.Server.Model;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static InventoryState ReceiveInventory(TcpClient client)
{
    client.GetStream().ReadTimeout = 2000;
    var packet = client.GetStream().HandlePacket() ?? throw new Exception("Missing inventory");
    Check(packet.Code == InventoryProtocol.StateCode &&
        InventoryProtocol.TryDeserialize(packet.Data, out _), "Invalid inventory packet");
    InventoryProtocol.TryDeserialize(packet.Data, out var state);
    return state!;
}

static InventoryState ReceiveCombatInventory(TcpClient client)
{
    client.GetStream().ReadTimeout = 2000;
    for (int i = 0; i < 30; i++)
    {
        var packet = client.GetStream().HandlePacket() ?? throw new Exception("Missing combat inventory");
        if (packet.Code == InventoryProtocol.StateCode &&
            InventoryProtocol.TryDeserialize(packet.Data, out var state)) return state!;
    }
    throw new Exception("Missing combat inventory");
}

static void ReceiveHeld(TcpClient client, int playerId, string itemId)
{
    client.GetStream().ReadTimeout = 2000;
    for (int i = 0; i < 30; i++)
    {
        var packet = client.GetStream().HandlePacket() ?? throw new Exception("Missing held-item state");
        if (packet.Code == 2)
        {
            var state = packet.AsType<PlayerStateData>();
            if (state.Id == playerId && state.HeldItemId == itemId) return;
        }
    }
    throw new Exception("Missing held-item state");
}

var baseRegistry = BlockRegistry.Create([typeof(BaseMod.Server.Shovel).Assembly]);
Check(baseRegistry.TryGetDurableItem("base:shovel", out var shovel) && shovel.MaxDurability == 100 &&
    baseRegistry.TryGetDurableItem("base:sword", out var sword) && sword.MaxDurability == 100,
    "Base durable items were not registered");
var slots = new InventorySlot?[InventoryProtocol.SlotCount];
slots[0] = new("test:tool", 1, 2);
slots[1] = new("test:stack", 7);
var bytes = InventoryProtocol.Serialize(new InventoryState(1, false, slots));
Check(InventoryProtocol.TryDeserialize(bytes, out var decoded) &&
    decoded!.Slots[0] == slots[0] && decoded.Slots[1] == slots[1], "Durability round-trip");
Check(!InventoryProtocol.IsValidItem(new("test:tool", 2, 1)) &&
    !InventoryProtocol.IsValidItem(new("test:tool", 1, 0)), "Invalid durable item accepted");
var bad = (byte[])bytes.Clone();
bad[^4] = 0; bad[^3] = 0; bad[^2] = 0; bad[^1] = 0;
Check(!InventoryProtocol.TryDeserialize(bad, out _), "Zero durability accepted");
Check(!InventoryProtocol.TryDeserialize(bytes[..^1], out _), "Truncated durability accepted");
var duplicate = bytes.Concat(bytes[^5..]).ToArray();
duplicate[bytes.Length - 6] = 2;
Check(!InventoryProtocol.TryDeserialize(duplicate, out _), "Duplicate durability slot accepted");
slots[0] = null;
var legacy = InventoryProtocol.Serialize(new InventoryState(1, false, slots));
Check(InventoryProtocol.TryDeserialize(legacy, out decoded) && decoded!.Slots[1] == slots[1], "Legacy state");

var factory = new DbFactory(args[0]);
using (var context = factory.CreateDbContext())
{
    context.Database.ExecuteSqlRaw("ALTER TABLE InventorySlots DROP COLUMN Durability");
}
factory = new DbFactory(args[0]);
Player player;
using (var context = factory.CreateDbContext())
{
    player = new Player { Username = "durability" };
    context.Players.Add(player);
    context.Chunks.Add(new Chunk { X = 0, Y = 0, Z = -1, Blocks = [
        new Block { X = 0, Y = 2, Z = 13, Type = "test:loose", Health = 20, Surface = true }
    ] });
    context.SaveChanges();
}
using var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
using var client = new TcpClient();
client.Connect((IPEndPoint)listener.LocalEndpoint);
using var socket = listener.AcceptTcpClient();
var connection = new NetworkPlayer(socket) { Player = player, HasTransform = true };
Server.Players.TryAdd(connection, 0);
var registry = new BlockRegistry();
registry.Register(new("test:dirt", "test:loose", MiningCategory: BlockMiningCategory.Loose));
registry.RegisterMiningTool(new TestTool());
var world = new EmptyWorld();
var baseInventory = new InventoryService(factory, new WorldGeometry(factory, world), baseRegistry);
baseInventory.SendInitial(connection);
var starter = ReceiveInventory(client);
Check(starter.Slots[3]?.Durability == 100 && starter.Slots[7]?.Durability == 100 &&
    starter.Slots[8]?.Durability == 128 && starter.Slots[5] == new InventorySlot("base:arrow", 20),
    "Starter durability or ordinary stack");
var inventory = new InventoryService(factory, new WorldGeometry(factory, world), registry);
inventory.SendInitial(connection);
ReceiveInventory(client);
using (var context = factory.CreateDbContext())
{
    context.Database.ExecuteSqlRaw("UPDATE InventorySlots SET ItemId = 'test:tool', Count = 2, Durability = NULL WHERE PlayerId = {0} AND Slot = 0", player.Id);
}
inventory.SendInitial(connection);
var migrated = ReceiveInventory(client);
Check(migrated.Slots[0] == new InventorySlot("test:tool", 1, 3) &&
    migrated.Slots.Count(slot => slot?.ItemId == "test:tool") == 2, "Legacy stack migration");
Check(!inventory.SetSlot(player.Id, 0, new("test:tool", 1, 4)) &&
    !inventory.SetSlot(player.Id, 0, new("test:tool", 2)), "Invalid durable grants accepted");
Check(inventory.Give(player.Username, new("test:tool", 2)), "Multiple tools grant");
var granted = ReceiveInventory(client);
Check(granted.Slots.Count(slot => slot?.ItemId == "test:tool" && slot.Durability == 3) == 4,
    "Tools stacked or missing durability");
Check(inventory.SetSlot(player.Id, 0, new("test:tool", 1, 2)), "Set worn tool");
ReceiveInventory(client);
inventory.HandlePacket(connection, new(InventoryProtocol.OperationCode, [InventoryProtocol.Swap, 0, 9]));
var swapped = ReceiveInventory(client);
Check(swapped.Slots[9] == new InventorySlot("test:tool", 1, 2), "Swap lost durability");
var service = new BlockInteractionService(factory, world, inventory, registry, (_, _, _) => { });
service.ChunkSent(connection, 0, 0, -1);
var hit = new BlockInteractionRequest(BlockInteractionProtocol.Mine, 0, 2, -3, 5, 9);
service.HandlePacket(connection, new(BlockInteractionProtocol.RequestCode, BlockInteractionProtocol.WriteRequest(hit with { Face = 4 })));
Check(inventory.GetSlot(connection, 9)?.Durability == 2, "Invalid hit wore tool");
void Mine(int expectedHealth, int? expectedDurability)
{
    connection.LastMineTicks = 0;
    service.HandlePacket(connection, new(BlockInteractionProtocol.RequestCode, BlockInteractionProtocol.WriteRequest(hit)));
    var update = client.GetStream().HandlePacket();
    Check(update?.Code == BlockInteractionProtocol.UpdateCode &&
        BlockInteractionProtocol.TryReadUpdate(update.Data, out var block) && block!.Health == expectedHealth, "Mining health");
    var state = ReceiveInventory(client);
    Check(state.Slots[9]?.Durability == expectedDurability, "Mining durability");
}
Mine(16, 1);
factory = new DbFactory(args[0]);
var reloaded = new InventoryService(factory, new WorldGeometry(factory, world), registry);
Check(reloaded.GetSlot(connection, 9)?.Durability == 1, "Durability not persisted");
service.HandlePacket(connection, new(BlockInteractionProtocol.RequestCode, BlockInteractionProtocol.WriteRequest(hit)));
Check(inventory.GetSlot(connection, 9)?.Durability == 1, "Cooldown wore tool");
Mine(12, null);
Check(reloaded.GetSlot(connection, 9) == null, "Exhausted tool persisted");
connection.LastMineTicks = 0;
service.HandlePacket(connection, new(BlockInteractionProtocol.RequestCode, BlockInteractionProtocol.WriteRequest(hit)));
var final = client.GetStream().HandlePacket();
Check(final?.Code == BlockInteractionProtocol.UpdateCode &&
    BlockInteractionProtocol.TryReadUpdate(final.Data, out var result) && result!.Health == 11, "Broken tool still effective");
Check(inventory.SetSlot(player.Id, 9, new("test:tool", 1, 2)), "Set mismatched tool");
ReceiveInventory(client);
using (var context = factory.CreateDbContext())
{
    var block = context.Blocks.Single();
    block.Type = "test:stone";
    context.SaveChanges();
}
Mine(10, 1);
using (var context = factory.CreateDbContext())
{
    context.Database.ExecuteSqlRaw("DELETE FROM InventorySlots WHERE PlayerId = {0}", player.Id);
    context.Database.ExecuteSqlRaw("""
        WITH RECURSIVE n(value) AS (SELECT 0 UNION ALL SELECT value + 1 FROM n WHERE value < 29)
        INSERT INTO InventorySlots (PlayerId, Slot, ItemId, Count)
        SELECT {0}, value, CASE WHEN value = 0 THEN 'test:tool' ELSE 'test:stack' END,
            CASE WHEN value = 0 THEN 2 ELSE 9999 END FROM n
        """, player.Id);
}
Check(!inventory.Give(player.Username, new("test:tool", 1)), "Full inventory accepted tool");
inventory.SendInitial(connection);
var full = ReceiveInventory(client);
Check(full.Slots[0] == new InventorySlot("test:tool", 2) &&
    full.Slots.Take(InventoryProtocol.StorageSlotCount).Skip(1).All(slot => slot == new InventorySlot("test:stack", 9999)) &&
    full.Slots.Skip(InventoryProtocol.StorageSlotCount).All(slot => slot == null), "Full legacy stack lost items");
Check(inventory.SetSlot(player.Id, 1, null), "Free slot");
var split = ReceiveInventory(client);
Check(split.Slots[0] == new InventorySlot("test:tool", 1, 3) &&
    split.Slots[1] == new InventorySlot("test:tool", 1, 3), "Legacy stack did not split when space became available");

Player victim;
using (var context = factory.CreateDbContext())
{
    context.Blocks.RemoveRange(context.Blocks);
    victim = context.Players.Add(new Player { Username = "victim", PositionZ = -3 }).Entity;
    context.SaveChanges();
}
using var victimClient = new TcpClient();
victimClient.Connect((IPEndPoint)listener.LocalEndpoint);
using var victimSocket = listener.AcceptTcpClient();
var victimConnection = new NetworkPlayer(victimSocket) { Player = victim, HasTransform = true,
    Transform = new PlayerTransformData { PositionZ = -3 } };
Server.Players.TryAdd(victimConnection, 0);
connection.VisiblePlayers.Add(victimConnection.Id);
victimConnection.VisiblePlayers.Add(connection.Id);
var combatGeometry = new WorldGeometry(factory, world);
var replication = new PlayerReplication(factory, combatGeometry);
Server.Inventory = baseInventory;
baseInventory.InventoryChanged += replication.NotifyInventoryChanged;
replication.UpdateSelectedHotbarSlot(connection, 3);
using (var context = factory.CreateDbContext())
    context.Database.ExecuteSqlRaw("UPDATE InventorySlots SET ItemId = {0}, Count = 2, Durability = NULL WHERE PlayerId = {1} AND Slot = 3",
        CombatProtocol.Sword, player.Id);
replication.Combat(connection, CombatProtocol.Melee, 3, victimConnection.Id, baseInventory);
Check(victimConnection.Stats.Get<int>("Health").Value == 20 &&
    baseInventory.GetSlot(connection, 3) == new InventorySlot(CombatProtocol.Sword, 2),
    "Unsplit legacy swords must not attack without durability");
Check(baseInventory.SetSlot(player.Id, 3, new(CombatProtocol.Sword, 1, 2)), "Grant sword");
Check(ReceiveCombatInventory(client).Slots[3]?.Durability == 2, "Sword grant inventory");
ReceiveHeld(victimClient, connection.Id, CombatProtocol.Sword);
Check(!baseInventory.TryWearItem(connection, 3, new(CombatProtocol.Sword, 1, 1)), "Stale sword state accepted");
replication.Combat(connection, CombatProtocol.Melee, 3, 0, baseInventory);
connection.Transform.RotationY = MathF.PI;
replication.Combat(connection, CombatProtocol.Melee, 3, victimConnection.Id, baseInventory);
connection.Transform.RotationY = 0;
connection.LastAttackUtc = DateTime.UtcNow;
replication.Combat(connection, CombatProtocol.Melee, 3, victimConnection.Id, baseInventory);
Check(baseInventory.GetSlot(connection, 3)?.Durability == 2 &&
    victimConnection.Stats.Get<int>("Health").Value == 20, "Miss or cooldown wore sword");
connection.LastAttackUtc = DateTime.MinValue;
replication.Combat(connection, CombatProtocol.Melee, 3, victimConnection.Id, baseInventory);
Check(victimConnection.Stats.Get<int>("Health").Value == 13 &&
    ReceiveCombatInventory(client).Slots[3]?.Durability == 1, "Sword hit did not apply damage and wear");
ReceiveHeld(victimClient, connection.Id, CombatProtocol.Sword);
var combatReload = new InventoryService(new DbFactory(args[0]), combatGeometry, baseRegistry);
Check(combatReload.GetSlot(connection, 3)?.Durability == 1, "Sword wear not persisted");
connection.LastAttackUtc = DateTime.MinValue;
replication.Combat(connection, CombatProtocol.Melee, 3, victimConnection.Id, baseInventory);
Check(victimConnection.Stats.Get<int>("Health").Value == 6 &&
    ReceiveCombatInventory(client).Slots[3] == null && combatReload.GetSlot(connection, 3) == null,
    "Final sword hit did not break and persist");
ReceiveHeld(victimClient, connection.Id, "");
connection.LastAttackUtc = DateTime.MinValue;
replication.Combat(connection, CombatProtocol.Melee, 3, victimConnection.Id, baseInventory);
Check(victimConnection.Stats.Get<int>("Health").Value == 2, "Unarmed melee changed");
Check(baseInventory.SetSlot(player.Id, 4, new(CombatProtocol.Bow, 1)) &&
    baseInventory.SetSlot(player.Id, 5, new(CombatProtocol.Arrow, 2)), "Grant bow and arrows");
ReceiveCombatInventory(client);
ReceiveCombatInventory(client);
connection.LastAttackUtc = DateTime.MinValue;
replication.Combat(connection, CombatProtocol.Shoot, 4, victimConnection.Id, baseInventory);
Check(victimConnection.Stats.Get<int>("Health").Value == 0 &&
    baseInventory.GetSlot(connection, 5)?.Count == 1, "Bow or arrows changed");
Server.Players.TryRemove(victimConnection, out _);
Server.Players.TryRemove(connection, out _);
Console.WriteLine("Durability probe passed");

sealed class TestTool : ModMiningTool
{
    public override string ItemId => "test:tool";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Loose;
    public override int MiningDamage => 4;
    public override int MaxDurability => 3;
}

sealed class EmptyWorld : WorldGen
{
    public override List<Block> GetChunkBlocks(int x, int y, int z) => [];
}
