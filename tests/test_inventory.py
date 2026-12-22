import subprocess
import tempfile
import unittest
from pathlib import Path
from xml.sax.saxutils import escape


ROOT = Path(__file__).resolve().parents[1]
SERVER = ROOT / "ModForge.Server" / "ModForge.Server.csproj"


HARNESS = r'''
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using Microsoft.EntityFrameworkCore;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server;
using ModForge.Server.Model;

static class Test
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static NetworkPacket Receive(TcpClient client)
    {
        client.GetStream().ReadTimeout = 1000;
        return client.GetStream().HandlePacket() ?? throw new Exception("Missing inventory packet");
    }
    static void NoPacket(TcpClient client)
    {
        client.GetStream().ReadTimeout = 150;
        Check(client.GetStream().HandlePacket() == null, "Unexpected inventory packet");
    }
    static InventoryState State(TcpClient client, bool readOnly)
    {
        var packet = Receive(client);
        Check(packet.Code == 10 && InventoryProtocol.TryDeserialize(packet.Data, out _), "Invalid inventory state packet");
        InventoryProtocol.TryDeserialize(packet.Data, out var state);
        Check(state!.ReadOnly == readOnly, "Wrong inventory access mode");
        return state;
    }
    static void Sql(DbFactory factory, string sql)
    {
        using var context = factory.CreateDbContext();
        context.Database.ExecuteSqlRaw(sql);
    }
    static void Main(string[] args)
    {
        var path = args[0];
        var factory = new DbFactory(path);
        Sql(factory, "DROP TABLE InventorySlots; DROP TABLE PlayerInventories; ALTER TABLE Players DROP COLUMN Health;");
        factory = new DbFactory(path);
        using (var context = factory.CreateDbContext())
        {
            context.Players.AddRange(new Player { Username = "observer", PositionY = 1 },
                new Player { Username = "sleeper", PositionX = 4, PositionY = 1 },
                new Player { Username = "dead", PositionX = 1, PositionY = 1, Health = 0 },
                new Player { Username = "far", PositionX = 6, PositionY = 1 });
            context.SaveChanges();
        }
        int observerId, sleeperId, deadId, farId;
        Player observer;
        using (var context = factory.CreateDbContext())
        {
            observer = context.Players.Single(p => p.Username == "observer");
            observerId = observer.Id;
            sleeperId = context.Players.Single(p => p.Username == "sleeper").Id;
            deadId = context.Players.Single(p => p.Username == "dead").Id;
            farId = context.Players.Single(p => p.Username == "far").Id;
        }
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        client.Connect((IPEndPoint)listener.LocalEndpoint);
        using var socket = listener.AcceptTcpClient();
        var connection = new NetworkPlayer(socket) { Player = observer, HasTransform = true,
            Transform = new PlayerTransformData { PositionY = 1, RotationY = -MathF.PI / 2 } };
        connection.VisibleSleepers.UnionWith(new[] { sleeperId, deadId, farId });
        Server.Players.TryAdd(connection, 0);
        var registry = new BlockRegistry();
        registry.RegisterEquipmentItem(new TestEquipment("test:helm", EquipmentKind.Helmet));
        registry.RegisterEquipmentItem(new TestEquipment("test:helm2", EquipmentKind.Helmet));
        registry.RegisterEquipmentItem(new TestEquipment("test:ring", EquipmentKind.Ring));
        var service = new InventoryService(factory, new WorldGeometry(factory, new TestWorld(false)), registry);
        service.SendInitial(connection);
        var initial = State(client, false);
        Check(initial.PlayerId == observerId && initial.Slots[0]?.ItemId == "base:survey" &&
            initial.Slots[1]?.ItemId == "base:clock" && initial.Slots[2]?.ItemId == "base:signal", "Starter items");

        service.HandlePacket(connection, new NetworkPacket(10, [1, 0, 10]));
        var moved = State(client, false);
        Check(moved.Slots[0] == null && moved.Slots[10]?.ItemId == "base:survey", "Move into empty slot");
        service.HandlePacket(connection, new NetworkPacket(10, [1, 1, 10]));
        moved = State(client, false);
        Check(moved.Slots[1]?.ItemId == "base:survey" && moved.Slots[10]?.ItemId == "base:clock", "Swap occupied slots");
        service.HandlePacket(connection, new NetworkPacket(InventoryProtocol.PredictedOperationCode,
            InventoryProtocol.PredictedSwap(42, 1, 2, moved)));
        var result = Receive(client);
        Check(result.Code == InventoryProtocol.PredictedOperationCode, "Predicted response code");
        Check(InventoryProtocol.TryReadPredictedResult(result.Data, out var requestId, out var predicted) &&
            requestId == 42 && predicted!.Slots[2]?.ItemId == "base:survey", "Predicted swap acknowledgement");
        var stale = predicted!;
        service.HandlePacket(connection, new NetworkPacket(InventoryProtocol.PredictedOperationCode,
            InventoryProtocol.PredictedSwap(43, 2, 1, predicted!)));
        result = Receive(client);
        Check(InventoryProtocol.TryReadPredictedResult(result.Data, out requestId, out predicted) &&
            requestId == 43 && predicted!.Slots[1]?.ItemId == "base:survey", "Ordered predicted acknowledgements");
        service.HandlePacket(connection, new NetworkPacket(InventoryProtocol.PredictedOperationCode,
            InventoryProtocol.PredictedSwap(46, 1, 2, stale)));
        result = Receive(client);
        Check(InventoryProtocol.TryReadPredictedResult(result.Data, out requestId, out predicted) &&
            requestId == 46 && predicted!.Slots[1]?.ItemId == "base:survey" && predicted.Slots[2]?.ItemId == "base:signal",
            "Stale predicted move must not move an unexpected item");
        service.HandlePacket(connection, new NetworkPacket(InventoryProtocol.PredictedOperationCode, [1, 0, 1, 0, 0, 0, 0]));
        NoPacket(client);
        foreach (byte[] invalid in new byte[][] { [], [1], [1, 0, 37], [2, 0, 1], [1, 0, 1, 0] })
        {
            service.HandlePacket(connection, new NetworkPacket(10, invalid));
            NoPacket(client);
        }
        factory = new DbFactory(path);
        service = new InventoryService(factory, new WorldGeometry(factory, new TestWorld(false)), registry);
        service.SendInitial(connection);
        moved = State(client, false);
        Check(moved.Slots[1]?.ItemId == "base:survey" && moved.Slots[10]?.ItemId == "base:clock", "Restart persistence");
        Check(service.SetSlot(observerId, 1, new InventorySlot("plugin:custom", 7)), "Plugin grant");
        Check(State(client, false).Slots[1] == new InventorySlot("plugin:custom", 7), "Plugin ID persistence");
        Check(!service.SetSlot(observerId, -1, new InventorySlot("plugin:custom", 1)) &&
            !service.SetSlot(observerId, 1, new InventorySlot("plugin:custom", 0)) &&
            !service.SetSlot(observerId, 1, new InventorySlot(new string('x', 129), 1)) &&
            !service.SetSlot(999999, 1, new InventorySlot("plugin:custom", 1)), "Invalid grants rejected");
        NoPacket(client);
        Check(service.Give("observer", new InventorySlot("plugin:custom", 3)), "Plugin stack grant");
        Check(State(client, false).Slots[1] == new InventorySlot("plugin:custom", 10), "Plugin stack count");
        Check(!service.Give("missing", new InventorySlot("plugin:custom", 1)) &&
            !service.Give("observer", new InventorySlot("plugin:custom", 0)), "Invalid give accepted");
        NoPacket(client);

        var dropClock = DateTimeOffset.UtcNow;
        var dropGeometry = new WorldGeometry(factory, new TestWorld(false), registry);
        var drops = new ItemDropService(factory, service, dropGeometry, () => dropClock);
        service.ItemDrops = drops;
        service.SendInitial(connection);
        moved = State(client, false);
        service.HandlePacket(connection, new(InventoryProtocol.PredictedOperationCode,
            InventoryProtocol.PredictedTransfer(50, 1, 15, 5, moved)));
        result = Receive(client);
        Check(InventoryProtocol.TryReadPredictedResult(result.Data, out requestId, out predicted) &&
            predicted!.Slots[1]?.Count == 5 && predicted.Slots[15]?.Count == 5, "Split stack");
        service.HandlePacket(connection, new(InventoryProtocol.PredictedOperationCode,
            InventoryProtocol.PredictedTransfer(51, 15, 1, 1, predicted!)));
        result = Receive(client);
        Check(InventoryProtocol.TryReadPredictedResult(result.Data, out requestId, out predicted) &&
            predicted!.Slots[1]?.Count == 6 && predicted.Slots[15]?.Count == 4, "Merge one item");
        service.HandlePacket(connection, new(InventoryProtocol.PredictedOperationCode,
            InventoryProtocol.PredictedTransfer(52, 15, InventoryProtocol.Outside, 3, predicted!)));
        var dropPacket = Receive(client);
        Check(dropPacket.Code == ItemDropProtocol.State && dropPacket.AsType<ItemDropStateData>().Count == 3,
            "Inventory drop not broadcast");
        result = Receive(client);
        Check(InventoryProtocol.TryReadPredictedResult(result.Data, out requestId, out predicted) &&
            predicted!.Slots[15]?.Count == 1, "Inventory drop did not remove exactly three items");
        dropClock = dropClock.AddSeconds(1);
        drops.Tick();
        while ((result = Receive(client)).Code == ItemDropProtocol.State) { }
        Check(result.Code == InventoryProtocol.StateCode, "Dropped stack was not picked up");
        Check(Receive(client).Code == ItemDropProtocol.Removal, "Collected drop was not removed");
        Check(service.SetSlot(observerId, 15, null), "Clear split slot");
        State(client, false);
        Check(service.SetSlot(observerId, 1, new InventorySlot("plugin:custom", 10)), "Restore test stack");
        State(client, false);
        using (var context = factory.CreateDbContext())
        {
            context.Chunks.Add(new Chunk { X = 25, Y = 0, Z = 25,
                Blocks = [new Block { X = 0, Y = 0, Z = 0, Type = "test:ground", Surface = true }] });
            context.SaveChanges();
        }
        List<(ItemDropStateData state, long created)> falling;
        using (var context = factory.CreateDbContext())
        {
            var db = context.Database.GetDbConnection();
            db.Open();
            using var transaction = db.BeginTransaction();
            falling = drops.Insert(db, transaction, new Vector3(400, 4, 400), [new InventorySlot("test:falling", 1)]);
            transaction.Commit();
        }
        drops.Publish(falling);
        for (int i = 0; i < 10; i++) drops.Tick();
        Check(falling[0].state.PositionY >= 0.61f && falling[0].state.PositionY < 0.73f,
            "Dropped item did not fall and stop on solid ground");
        var restored = new ItemDropService(factory, service, dropGeometry, () => dropClock);
        using (var context = factory.CreateDbContext())
        {
            var sql = context.Database.GetDbConnection();
            sql.Open();
            using var command = sql.CreateCommand();
            command.CommandText = "SELECT Y FROM WorldItemDrops WHERE ItemId = 'test:falling'";
            Check(Convert.ToDouble(command.ExecuteScalar()) < 0.73, "Drop position did not persist");
        }
        dropClock = dropClock.AddMinutes(3);
        restored.Tick();
        using (var context = factory.CreateDbContext())
        {
            var sql = context.Database.GetDbConnection();
            sql.Open();
            using var command = sql.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM WorldItemDrops WHERE ItemId = 'test:falling'";
            Check(Convert.ToInt32(command.ExecuteScalar()) == 0, "Expired drop survived restart");
        }

        Check(service.SetSlot(observerId, 20, new InventorySlot("test:helm", 1)), "Grant helmet");
        State(client, false);
        service.HandlePacket(connection, new NetworkPacket(10, [1, 20, 30]));
        moved = State(client, false);
        Check(moved.Slots[20] == null && moved.Slots[30]?.ItemId == "test:helm", "Equip into empty slot");
        Check(service.SetSlot(observerId, 20, new InventorySlot("test:helm2", 1)), "Grant second helmet");
        State(client, false);
        service.HandlePacket(connection, new NetworkPacket(10, [1, 20, 30]));
        moved = State(client, false);
        Check(moved.Slots[20]?.ItemId == "test:helm" && moved.Slots[30]?.ItemId == "test:helm2", "Swap equipment");
        service.HandlePacket(connection, new NetworkPacket(10, [1, 1, 30]));
        moved = State(client, false);
        Check(moved.Slots[1]?.Count == 10 && moved.Slots[30]?.ItemId == "test:helm2", "Reject mismatched equipment");
        service.HandlePacket(connection, new NetworkPacket(InventoryProtocol.PredictedOperationCode,
            InventoryProtocol.PredictedSwap(45, 1, 30, moved)));
        result = Receive(client);
        Check(InventoryProtocol.TryReadPredictedResult(result.Data, out requestId, out predicted) &&
            requestId == 45 && predicted!.Slots[1]?.Count == 10 && predicted.Slots[30]?.ItemId == "test:helm2",
            "Rejected equipment prediction must return unchanged state");
        service.HandlePacket(connection, new NetworkPacket(InventoryProtocol.PredictedOperationCode,
            InventoryProtocol.PredictedTransfer(46, 1, 30, 1, moved)));
        result = Receive(client);
        Check(InventoryProtocol.TryReadPredictedResult(result.Data, out requestId, out predicted) &&
            requestId == 46 && predicted!.Slots[1]?.Count == 10 && predicted.Slots[30]?.ItemId == "test:helm2",
            "Rejected equipment transfer must return unchanged state");
        var staleSlots = (InventorySlot?[])moved.Slots.Clone();
        staleSlots[1] = new InventorySlot("plugin:custom", 9);
        service.HandlePacket(connection, new NetworkPacket(InventoryProtocol.PredictedOperationCode,
            InventoryProtocol.PredictedTransfer(47, 1, 25, 1, moved with { Slots = staleSlots })));
        result = Receive(client);
        Check(InventoryProtocol.TryReadPredictedResult(result.Data, out requestId, out predicted) &&
            requestId == 47 && predicted!.Slots[1]?.Count == 10 && predicted.Slots[25] == null,
            "Stale transfer must return unchanged authoritative state");
        Check(!service.SetSlot(observerId, 30, new InventorySlot("test:helm", 2)) &&
              !service.SetSlot(observerId, 31, new InventorySlot("test:helm", 1)) &&
              !service.SetSlot(observerId, 22, new InventorySlot("test:ring", 2)), "Reject invalid equipment grants");
        Check(service.SetSlot(observerId, 35, new InventorySlot("test:ring", 1)) &&
              service.SetSlot(observerId, 36, new InventorySlot("test:ring", 1)), "Both ring slots");
        State(client, false); State(client, false);
        Check(service.Give("observer", new InventorySlot("test:ring", 2)), "Give equipment");
        moved = State(client, false);
        Check(moved.Slots.Take(InventoryProtocol.StorageSlotCount).Count(slot => slot == new InventorySlot("test:ring", 1)) == 2,
              "Equipment grants must not stack");
        Sql(factory, $"INSERT INTO InventorySlots (PlayerId, Slot, ItemId, Count) VALUES ({observerId}, 22, 'test:ring', 2)");
        service = new InventoryService(new DbFactory(path), new WorldGeometry(factory, new TestWorld(false)), registry);
        service.SendInitial(connection);
        moved = State(client, false);
        Check(moved.Slots[30]?.ItemId == "test:helm2" && moved.Slots[35]?.ItemId == "test:ring" &&
              moved.Slots[36]?.ItemId == "test:ring", "Equipment persistence");
        Check(moved.Slots.Take(InventoryProtocol.StorageSlotCount).Count(slot => slot == new InventorySlot("test:ring", 1)) == 4,
              "Legacy equipment stack migration");
        Check(!service.SetSlot(observerId, 2, new InventorySlot("test:item", InventoryProtocol.MaxStack + 1)),
              "Reject oversized stacks");
        Check(service.SetSlot(observerId, 21, new InventorySlot("test:stack", InventoryProtocol.MaxStack - 1)), "Set near-full stack");
        State(client, false);
        Check(service.Give("observer", new InventorySlot("test:stack", 2)), "Give across stack limit");
        moved = State(client, false);
        Check(moved.Slots[21]?.Count == InventoryProtocol.MaxStack &&
              moved.Slots.Take(InventoryProtocol.StorageSlotCount).Any(slot => slot == new InventorySlot("test:stack", 1)),
              "Stack overflow goes to another storage slot");

        foreach (int id in new[] { -1, 0, observerId, deadId, farId, 999999 })
        {
            var bytes = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(bytes, id);
            service.HandlePacket(connection, new NetworkPacket(11, bytes));
            NoPacket(client);
        }
        service.HandlePacket(connection, new NetworkPacket(11, [1, 2, 3]));
        NoPacket(client);
        connection.Transform.RotationY = 0;
        service.HandlePacket(connection, new NetworkPacket(11, InventoryProtocol.InspectRequest(sleeperId)));
        NoPacket(client);
        connection.Transform.RotationY = -MathF.PI / 2;
        service.HandlePacket(connection, new NetworkPacket(11, InventoryProtocol.InspectRequest(sleeperId)));
        var sleeper = State(client, true);
        Check(sleeper.PlayerId == sleeperId && sleeper.Slots[0]?.ItemId == "base:survey", "Offline inventory");
        service.HandlePacket(connection, new NetworkPacket(10, [1, 0, 5]));
        State(client, false);
        service.HandlePacket(connection, new NetworkPacket(11, InventoryProtocol.InspectRequest(sleeperId)));
        Check(State(client, true).Slots[0]?.ItemId == "base:survey", "Cannot mutate inspected inventory");

        using var secondClient = new TcpClient();
        secondClient.Connect((IPEndPoint)listener.LocalEndpoint);
        using var secondSocket = listener.AcceptTcpClient();
        Player sleeperPlayer;
        using (var context = factory.CreateDbContext()) sleeperPlayer = context.Players.Single(p => p.Id == sleeperId);
        var online = new NetworkPlayer(secondSocket) { Player = sleeperPlayer };
        Server.Players.TryAdd(online, 0);
        service.HandlePacket(connection, new NetworkPacket(11, InventoryProtocol.InspectRequest(sleeperId)));
        NoPacket(client);
        Server.Players.TryRemove(online, out _);
        var blocked = new InventoryService(factory, new WorldGeometry(factory, new TestWorld(true)));
        blocked.HandlePacket(connection, new NetworkPacket(11, InventoryProtocol.InspectRequest(sleeperId)));
        NoPacket(client);
        connection.AwaitingCorrection = true;
        service.HandlePacket(connection, new NetworkPacket(11, InventoryProtocol.InspectRequest(sleeperId)));
        NoPacket(client);
        connection.AwaitingCorrection = false;
        connection.Stats.Get<int>("Health").Value = 0;
        service.HandlePacket(connection, new NetworkPacket(10, [1, 0, 1]));
        NoPacket(client);
        service.HandlePacket(connection, new NetworkPacket(InventoryProtocol.PredictedOperationCode,
            InventoryProtocol.PredictedSwap(44, 1, 10,
                new InventoryState(observerId, false, new InventorySlot?[InventoryProtocol.SlotCount]))));
        result = Receive(client);
        Check(InventoryProtocol.TryReadPredictedResult(result.Data, out requestId, out predicted) &&
            requestId == 44 && predicted!.Slots[1]?.ItemId == "plugin:custom",
            "Rejected predicted move must receive an authoritative acknowledgement");
        connection.Stats.Get<int>("Health").Value = 20;

        Sql(factory, $"DELETE FROM InventorySlots WHERE PlayerId = {observerId}; " +
            $"WITH RECURSIVE n(value) AS (SELECT 0 UNION ALL SELECT value + 1 FROM n WHERE value < 29) " +
            $"INSERT INTO InventorySlots (PlayerId, Slot, ItemId, Count) SELECT {observerId}, value, 'full:item', 9999 FROM n;");
        Check(!service.Give("observer", new InventorySlot("plugin:custom", 1)), "Full inventory accepted item");
        service.SendInitial(connection);
        Check(State(client, false).Slots.Take(InventoryProtocol.StorageSlotCount).All(slot => slot == new InventorySlot("full:item", 9999)), "Full inventory changed");
        List<(ItemDropStateData state, long created)> fullDrop;
        using (var context = factory.CreateDbContext())
        {
            var db = context.Database.GetDbConnection();
            db.Open();
            using var transaction = db.BeginTransaction();
            fullDrop = drops.Insert(db, transaction, new Vector3(0, 2, 0), [new InventorySlot("test:overflow", 1)]);
            transaction.Commit();
        }
        drops.Publish(fullDrop);
        Check(Receive(client).Code == ItemDropProtocol.State, "Full-inventory drop was not spawned");
        dropClock = dropClock.AddSeconds(1);
        drops.Tick();
        Check(Receive(client).Code == ItemDropProtocol.State, "Full-inventory drop did not fall");
        using (var context = factory.CreateDbContext())
        {
            var db = context.Database.GetDbConnection();
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM WorldItemDrops WHERE ItemId = 'test:overflow'";
            Check(Convert.ToInt32(command.ExecuteScalar()) == 1, "Full inventory destroyed the drop");
        }
        Sql(factory, $"DELETE FROM InventorySlots WHERE PlayerId = {observerId}");
        service.SendInitial(connection);
        Check(State(client, false).Slots.All(slot => slot == null), "Empty inventory must stay empty");
        var malformed = new byte[] { 1, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0, 2, 0xff, 0xff };
        Check(!InventoryProtocol.TryDeserialize(malformed, out _), "Invalid UTF-8 rejected");
        Check(!InventoryProtocol.TryDeserialize(new byte[5000], out _), "Oversized state rejected");
        Server.Players.TryRemove(connection, out _);
        Console.WriteLine("inventory integration passed");
    }
}

sealed class TestWorld(bool wall) : WorldGen
{
    public override List<Block> GetChunkBlocks(int x, int y, int z)
    {
        if (wall && x == 0 && y == 0 && z == 0)
            return [new Block { X = 2, Y = 3, Z = 0, Type = "wall" }];
        return [];
    }
}
sealed class TestEquipment(string id, EquipmentKind kind) : ModEquipmentItem
{
    public override string ItemId => id;
    public override EquipmentKind EquipmentKind => kind;
}
'''


class InventoryTests(unittest.TestCase):
    def test_inventory_service_protocol_migration_and_security(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)
            project = f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
  <ItemGroup><ProjectReference Include="{escape(str(SERVER))}" AdditionalProperties="BuildBaseMods=false" /></ItemGroup>
</Project>'''
            (path / "Probe.csproj").write_text(project)
            (path / "Program.cs").write_text(HARNESS)
            result = subprocess.run(["dotnet", "run", "--project", str(path / "Probe.csproj"), "--", str(path / "old.db")],
                                    capture_output=True, text=True, timeout=120)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn("inventory integration passed", result.stdout)


if __name__ == "__main__":
    unittest.main()