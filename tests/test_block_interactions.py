import subprocess
import sqlite3
import struct
import tempfile
import time
import unittest
from pathlib import Path
from xml.sax.saxutils import escape
from test_server_tracking import ServerFixture, receive, send_packet
from test_sleeping import packets_until_chat


ROOT = Path(__file__).resolve().parents[1]
SERVER = ROOT / "ModForge.Server" / "ModForge.Server.csproj"

HARNESS = r'''
using System.Net;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server;
using ModForge.Server.Model;

static class Probe
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static NetworkPacket Receive(TcpClient client)
    {
        client.GetStream().ReadTimeout = 2000;
        return client.GetStream().HandlePacket() ?? throw new Exception("Missing packet");
    }
    static void Main(string[] args)
    {
        var factory = new DbFactory(args[0]);
        using (var context = factory.CreateDbContext())
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE Blocks DROP COLUMN Health");
        }
        factory = new DbFactory(args[0]);
        Player player;
        using (var context = factory.CreateDbContext())
        {
            player = new Player { Username = "tester" };
            context.Players.Add(player);
            context.Chunks.Add(new Chunk { X = 0, Y = 0, Z = -1, Blocks = [
                new Block { X = 0, Y = 2, Z = 13, Type = "ModForge.Client.Mods.Base.StoneBlock", Health = 2, Surface = true }
            ] });
            context.SaveChanges();
        }
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        client.Connect((IPEndPoint)listener.LocalEndpoint);
        using var socket = listener.AcceptTcpClient();
        var connection = new NetworkPlayer(socket) { Player = player, HasTransform = true,
            Transform = new PlayerTransformData() };
        Server.Players.TryAdd(connection, 0);
        var world = new EmptyWorld();
        var inventory = new InventoryService(factory, new WorldGeometry(factory, world));
        var registry = BlockRegistry.Create([]);
        registry.Register(new BlockDefinition("base:stone", "BaseMod.Client.StoneBlock"));
        registry.Register(new BlockDefinition("base:dirt", "BaseMod.Client.DirtBlock",
            MiningCategory: BlockMiningCategory.Loose));
        registry.RegisterMiningTool(new ProbeShovel());
        registry.Register(new BlockDefinition("mod:block", "Example.Mod.Block", 7));
        Check(registry.TryGet("mod:block", out var modBlock) && modBlock.MaxHealth == 7, "mod registry");
        int invalidations = 0;
        var service = new BlockInteractionService(factory, world, inventory, registry, (_, _, _) => invalidations++);
        service.ChunkSent(connection, 0, 0, -1);
        Check(BlockInteractionProtocol.TryReadUpdate(Receive(client).Data, out var initial) && initial!.Health == 2, "health snapshot");
        using var observerClient = new TcpClient();
        observerClient.Connect((IPEndPoint)listener.LocalEndpoint);
        using var observerSocket = listener.AcceptTcpClient();
        var observer = new NetworkPlayer(observerSocket);
        Server.Players.TryAdd(observer, 0);
        service.ChunkSent(observer, 0, 0, -1);
        Receive(observerClient);
        using var unloadedClient = new TcpClient();
        unloadedClient.Connect((IPEndPoint)listener.LocalEndpoint);
        using var unloadedSocket = listener.AcceptTcpClient();
        var unloaded = new NetworkPlayer(unloadedSocket);
        Server.Players.TryAdd(unloaded, 0);
        string stone = "base:stone";
        Check(inventory.SetSlot(player.Id, 5, new InventorySlot(stone, 2)), "grant failed");
        Receive(client);
        var request = new BlockInteractionRequest(BlockInteractionProtocol.Place, 0, 2, -3, 5, 7);
        service.HandlePacket(connection, new(18, BlockInteractionProtocol.WriteRequest(request)));
        using (var context = factory.CreateDbContext())
            Check(context.Blocks.Count() == 1, "forged slot placed block");
        Check(inventory.SetSlot(player.Id, 7, new InventorySlot("plugin:unregistered", 1)), "grant failed");
        Receive(client);
        service.HandlePacket(connection, new(18, BlockInteractionProtocol.WriteRequest(request)));
        using (var context = factory.CreateDbContext())
            Check(context.Blocks.Count() == 1, "unregistered item placed block");
        request = request with { Slot = 5 };
        service.HandlePacket(connection, new(18, BlockInteractionProtocol.WriteRequest(request with { Face = 4 })));
        service.HandlePacket(connection, new(18, BlockInteractionProtocol.WriteRequest(request with { Z = -10 })));
        using (var context = factory.CreateDbContext())
            Check(context.Blocks.Count() == 1, "wrong face or out-of-range block accepted");
        using (var context = factory.CreateDbContext())
        {
            context.Players.Add(new Player { Username = "sleeper", PositionX = 0.7, PositionZ = -2 });
            context.SaveChanges();
        }
        service.HandlePacket(connection, new(18, BlockInteractionProtocol.WriteRequest(request)));
        using (var context = factory.CreateDbContext())
        {
            Check(context.Blocks.Count() == 1, "placed block overlapping sleeper");
            var sleeper = context.Players.Single(value => value.Username == "sleeper");
            sleeper.PositionX = 0;
            sleeper.PositionZ = -1;
            context.SaveChanges();
        }
        service.HandlePacket(connection, new(18, BlockInteractionProtocol.WriteRequest(request)));
        using (var context = factory.CreateDbContext())
        {
            Check(context.Blocks.Count() == 1, "placed through player");
            context.Players.Remove(context.Players.Single(value => value.Username == "sleeper"));
            context.SaveChanges();
        }
        service.HandlePacket(connection, new(18, BlockInteractionProtocol.WriteRequest(request)));
        Check(BlockInteractionProtocol.TryReadUpdate(Receive(client).Data, out var placed) && placed!.Z == -2 && placed.Health == 20, "place broadcast");
        Check(BlockInteractionProtocol.TryReadUpdate(Receive(observerClient).Data, out var observerUpdate) && observerUpdate!.Z == -2, "observer broadcast");
        Check(!unloadedClient.GetStream().DataAvailable, "broadcast sent to unloaded observer");
        Check(InventoryProtocol.TryDeserialize(Receive(client).Data, out var state) && state!.Slots[5]!.Count == 1, "inventory decrement");
        using (var context = factory.CreateDbContext())
            Check(context.Blocks.Count() == 2, "placement not persisted");
        service.HandlePacket(connection, new(18, BlockInteractionProtocol.WriteRequest(request)));
        using (var context = factory.CreateDbContext())
            Check(context.Blocks.Count() == 2, "occupied target overwritten");
        var mine = new BlockInteractionRequest(BlockInteractionProtocol.Mine, 0, 2, -2, 5, 5);
        for (int index = 0; index < 20; index++)
        {
            System.Threading.Thread.Sleep(160);
            service.HandlePacket(connection, new(18, BlockInteractionProtocol.WriteRequest(mine)));
            var packet = Receive(client);
            Check(BlockInteractionProtocol.TryReadUpdate(packet.Data, out var update) && update!.Health == 19 - index, "mining health");
        }
        var neighbor = Receive(client);
        Check(BlockInteractionProtocol.TryReadUpdate(neighbor.Data, out var revealed) && revealed!.Z == -3 && revealed.Health == 2, "neighbor reveal");
        Check(InventoryProtocol.TryDeserialize(Receive(client).Data, out _), "collected block inventory");
        factory = new DbFactory(args[0]);
        using (var context = factory.CreateDbContext())
        {
            var block = context.Blocks.Single();
            Check(block.Z == 13 && block.HealthStat.Value == 2, "restart persistence");
            block.Type = "ModForge.Client.Mods.Base.DirtBlock";
            block.Health = 20;
            context.SaveChanges();
        }
        Check(inventory.SetSlot(player.Id, 7, new InventorySlot("base:shovel", 1)), "grant shovel");
        Receive(client);
        var target = new BlockInteractionRequest(BlockInteractionProtocol.Mine, 0, 2, -3, 5, 7);
        void Hit(BlockInteractionRequest hit, int health)
        {
            connection.LastMineTicks = 0;
            service.HandlePacket(connection, new(18, BlockInteractionProtocol.WriteRequest(hit)));
            Check(BlockInteractionProtocol.TryReadUpdate(Receive(client).Data, out var update) &&
                update!.Health == health, $"mining health should be {health}");
        }
        Hit(target with { Slot = 5 }, 19);
        Hit(target, 15);
        service.HandlePacket(connection, new(18, BlockInteractionProtocol.WriteRequest(target)));
        using (var context = factory.CreateDbContext())
            Check(context.Blocks.Single().Health == 15, "shovel bypassed mining cooldown");
        Check(inventory.GetSlot(connection, 7) == new InventorySlot("base:shovel", 1), "shovel consumed");
        Check(inventory.SetSlot(player.Id, 10, new InventorySlot("base:shovel", 1)), "grant stored shovel");
        Receive(client);
        Hit(target with { Slot = 10 }, 14);
        using (var context = factory.CreateDbContext())
        {
            var block = context.Blocks.Single();
            block.Type = "BaseMod.Client.StoneBlock";
            block.Health = 20;
            context.SaveChanges();
        }
        Hit(target, 19);
        using (var context = factory.CreateDbContext())
        {
            var block = context.Blocks.Single();
            block.Type = "Unknown.Block";
            block.Health = 20;
            context.SaveChanges();
        }
        Hit(target, 19);
        using (var context = factory.CreateDbContext())
        {
            var block = context.Blocks.Single();
            block.Type = "BaseMod.Client.DirtBlock";
            block.Health = 2;
            context.SaveChanges();
        }
        Hit(target, 0);
        Check(InventoryProtocol.TryDeserialize(Receive(client).Data, out var collected) &&
            collected!.Slots[6]!.Count == 21, "shovel-mined block was not collected");
        using (var context = factory.CreateDbContext())
            Check(!context.Blocks.Any(), "shovel-mined block was not removed");
        Check(invalidations >= 21, "geometry invalidation");
        Check(!BlockInteractionProtocol.TryReadRequest(new byte[16], out _), "oversized request accepted");
        Check(!BlockInteractionProtocol.TryReadUpdate(new byte[200], out _), "oversized update accepted");
        Server.Players.TryRemove(connection, out _);
        Server.Players.TryRemove(observer, out _);
        Server.Players.TryRemove(unloaded, out _);
        Console.WriteLine("block interaction passed");
    }
}
sealed class ProbeShovel : ModMiningTool
{
    public override string ItemId => "base:shovel";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Loose;
    public override int MiningDamage => 4;
}
sealed class EmptyWorld : WorldGen
{
    public override List<Block> GetChunkBlocks(int x, int y, int z) => [];
}
'''


class BlockInteractionTests(unittest.TestCase):
    def test_server_authority_and_persistence(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)
            project = f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
  <ItemGroup><ProjectReference Include="{escape(str(SERVER))}" AdditionalProperties="BuildBaseMods=false" /></ItemGroup>
</Project>'''
            (path / "Probe.csproj").write_text(project)
            (path / "Program.cs").write_text(HARNESS)
            result = subprocess.run(["dotnet", "run", "--project", str(path / "Probe.csproj"), "--", str(path / "world.db")],
                                    capture_output=True, text=True, timeout=120)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn("block interaction passed", result.stdout)


class BlockNetworkTests(ServerFixture):
    def test_place_mine_collect_and_chunk_unload(self):
        self.seed("Alice", 0, 0.6, 2)
        self.seed("Bob", 3, 0.6, 2)
        with sqlite3.connect(self.database) as database:
            chunk = database.execute("INSERT INTO Chunks (X, Y, Z) VALUES (0, 0, 0)").lastrowid
            database.execute("INSERT INTO Blocks (X, Y, Z, Type, Surface, Opaque, Health, ChunkId) "
                             "VALUES (0, 2, 0, 'ModForge.Client.Blocks.BasicBlock', 1, 1, 20, ?)", (chunk,))
        alice, _, _ = self.connect("Alice")
        bob, _, _ = self.connect("Bob")
        for client in (alice, bob):
            send_packet(client, 1, struct.pack("<3i", 0, 0, 0))
            receive(client, 1)

        send_packet(alice, 18, struct.pack("<BiiiBB", 1, 0, 2, 0, 5, 6))
        placed = receive(alice, 19)
        self.assertEqual(struct.unpack_from("<4i", placed), (0, 2, 1, 20))
        self.assertIn(b"DirtBlock", placed)
        self.assertEqual(receive(bob, 19), placed)
        with sqlite3.connect(self.database) as database:
            self.assertEqual(database.execute("SELECT Count FROM InventorySlots WHERE PlayerId = "
                                              "(SELECT Id FROM Players WHERE Username='Alice') AND Slot=6").fetchone()[0], 19)

        send_packet(bob, 22, struct.pack("<3i", 0, 0, 0))
        for health in range(19, -1, -1):
            time.sleep(0.16)
            send_packet(alice, 18, struct.pack("<BiiiBB", 0, 0, 2, 1, 5, 6))
            update = receive(alice, 19, lambda payload: struct.unpack_from("<3i", payload) == (0, 2, 1))
            self.assertEqual(struct.unpack_from("<i", update, 12)[0], health)
        self.assertFalse(any(code == 19 for code, _ in packets_until_chat(bob, "unloaded-check")))
        with sqlite3.connect(self.database) as database:
            self.assertEqual(database.execute("SELECT Count FROM InventorySlots WHERE PlayerId = "
                                              "(SELECT Id FROM Players WHERE Username='Alice') AND Slot=6").fetchone()[0], 20)
            self.assertEqual(database.execute("SELECT COUNT(*) FROM Blocks WHERE ChunkId=? AND X=0 AND Y=2 AND Z=1", (chunk,)).fetchone()[0], 0)