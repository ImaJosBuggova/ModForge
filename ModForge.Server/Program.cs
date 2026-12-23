using System.Text;
using System.Net;
using System.Buffers.Binary;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server;
using ModForge.Server.Model;

ModLoader.LoadMods();
WorldWeather.RegisterLoadedMods();

DirectoryInfo saveDir;
if (args.Length == 0)
    saveDir = Startup.SelectOrCreateSave();
else if (args.Length == 4 && args[0] == "--save" && args[2] == "--port" &&
         int.TryParse(args[3], out var port) && port > 0 && port <= 65535)
{
    saveDir = new DirectoryInfo(args[1]);
    if (!saveDir.Exists || saveDir.GetFiles("*.worldgen").Length != 1)
        throw new ArgumentException("Save must exist and contain exactly one world generator marker.");
    Server.Settings.Port = port;
    Server.BindAddress = IPAddress.Loopback;
    Server.ConfigureWorld(saveDir);
}
else
    throw new ArgumentException("Usage: ModForge.Server [--save <directory> --port <port>]");

var dbFactory = new DbFactory(Path.Combine(saveDir.FullName, "data.db"));
var worldGenTypeStr = Path.GetFileNameWithoutExtension(saveDir.GetFiles("*.worldgen").FirstOrDefault()?.Name) ?? string.Empty;
var worldGenType = ModLoader.ResolveWorldGenerator(worldGenTypeStr)
    ?? throw new InvalidOperationException($"World generator '{worldGenTypeStr}' was not found. Install its server mod in Mods.");
var worldGen = (WorldGen)Activator.CreateInstance(worldGenType)!;
var blockRegistry = BlockRegistry.Create(ModLoader.LoadedAssemblies);
var geometry = new WorldGeometry(dbFactory, worldGen, blockRegistry);
var replication = new PlayerReplication(dbFactory, geometry);
var inventory = new InventoryService(dbFactory, geometry, blockRegistry);
var crafting = new CraftingService(inventory, blockRegistry, ModLoader.LoadedAssemblies);
Server.Inventory = inventory;
inventory.InventoryChanged += replication.NotifyInventoryChanged;
var itemDrops = new ItemDropService(dbFactory, inventory, geometry);
inventory.ItemDrops = itemDrops;
var blocks = new BlockInteractionService(dbFactory, worldGen, inventory,
    blockRegistry, geometry.Invalidate, itemDrops);
var chunkRequests = new ChunkRequestService(dbFactory, worldGen, blocks, blockRegistry);
var entities = new EntityService(dbFactory, geometry, ModLoader.LoadedAssemblies);
Server.Commands.RegisterEntities(entities, replication.Teleport);
Server.PlayerDisconnected += replication.SavePlayerState;
Server.PlayerDisconnected += _ => replication.RefreshVisibility();
Server.PlayerDisconnected += entities.ForgetObserver;
Server.PlayerDisconnected += itemDrops.ForgetObserver;

void RefreshDeadObserver(int playerId)
{
    var player = Server.Players.Keys.FirstOrDefault(candidate => candidate.Player?.Id == playerId);
    if (player == null || player.Stats.Get<int>("Health").Value != 0) return;
    entities.RefreshObserver(player);
    itemDrops.RefreshObserver(player);
}

Server.PacketReceived += (sender, packet) =>
{
    var client = (NetworkPlayer?)sender;
    if(client == null) return;
    if (packet.Code == PingProtocol.Code)
    {
        if (client.Player == null || packet.Data.Length != PingProtocol.PayloadSize) return;
        try { client.Stream.SendPacket(new(PingProtocol.Code, packet.Data)); }
        catch (IOException exception) { Console.Error.WriteLine($"Ping response failed: {exception.Message}"); }
        catch (ObjectDisposedException exception) { Console.Error.WriteLine($"Ping response failed: {exception.Message}"); }
        return;
    }
    if (blocks.HandlePacket(client, packet)) return;
    if (replication.HandleSelectedHotbarPacket(client, packet)) return;
    if (packet.Code == 15)
    {
        if (packet.Data.Length == 1 && client.Player != null)
        {
            replication.UpdateRenderDistance(client, packet.Data[0]);
            entities.RefreshObserver(client);
            itemDrops.RefreshObserver(client);
        }
        return;
    }
    if (inventory.HandlePacket(client, packet)) return;
    if (crafting.HandlePacket(client, packet)) return;

    if(packet.Code == 0) // LOGIN MSG
    {
        bool newLogin = client.Player == null;
        replication.Login(client, Encoding.UTF8.GetString(packet.Data));
        if (newLogin && client.Player != null && client.Connected)
        {
            Server.Weather.SendTo(client);
            inventory.SendInitial(client);
            crafting.SendCatalog(client);
            entities.RefreshObserver(client);
            itemDrops.RefreshObserver(client);
        }
    }
    else if (packet.Code == ChatProtocol.ClientMessage)
        Server.Commands.HandleMessage(client, packet.Data);
    else if (packet.Code == 1) // GET CHUNK
    {
        if (client.Player == null) return;
        if (packet.Data.Length != 3 * sizeof(int))
        {
            Console.WriteLine($"Invalid chunk request from {client.Player.Username}.");
            return;
        }
        var request = new ChunkRequestData();
        request.Deserialize(packet.Data);
        chunkRequests.TryQueue(client, request);
    }
    else if (packet.Code == ChunkBatchProtocol.RequestCode)
    {
        if (client.Player == null) return;
        if (!ChunkBatchProtocol.TryReadRequest(packet.Data, out var batch))
        {
            Console.Error.WriteLine($"Invalid chunk batch request from {client.Player.Username}.");
            return;
        }
        chunkRequests.TryQueueBatch(client, batch);
    }
    else if (packet.Code == ChunkBatchProtocol.AreaCode)
    {
        if (client.Player == null) return;
        if (!ChunkBatchProtocol.TryReadAreaRequest(packet.Data, out int id, out int x, out int y, out int z,
            out int radius, out int retainRadius, out bool resetSubscriptions, out var forward))
        {
            Console.Error.WriteLine($"Invalid chunk area request from {client.Player.Username}.");
            return;
        }
        chunkRequests.QueueArea(client, id, x, y, z, radius, retainRadius, resetSubscriptions, forward);
    }
    else if(packet.Code == 2)
    {
        if(client.Player == null) return;
        if (packet.Data.Length != 5 * sizeof(float))
        {
            Console.WriteLine($"Invalid transform packet from {client.Player.Username}: expected 20 bytes.");
            return;
        }
        var transform = new PlayerTransformData();
        transform.Deserialize(packet.Data);
        if (!float.IsFinite(transform.PositionX) || !float.IsFinite(transform.PositionY) ||
            !float.IsFinite(transform.PositionZ) || !float.IsFinite(transform.RotationX) ||
            !float.IsFinite(transform.RotationY) || Math.Abs(transform.PositionX) > 10_000_000 ||
            Math.Abs(transform.PositionY) > 10_000_000 || Math.Abs(transform.PositionZ) > 10_000_000)
        {
            Console.WriteLine($"Invalid transform packet from {client.Player.Username}: coordinates must be finite and within world bounds.");
            return;
        }
        bool crossedChunk =
            Math.Floor(client.Transform.PositionX / WorldSettings.ChunkSize) != Math.Floor(transform.PositionX / WorldSettings.ChunkSize) ||
            Math.Floor(client.Transform.PositionY / WorldSettings.ChunkSize) != Math.Floor(transform.PositionY / WorldSettings.ChunkSize) ||
            Math.Floor(client.Transform.PositionZ / WorldSettings.ChunkSize) != Math.Floor(transform.PositionZ / WorldSettings.ChunkSize);
        if (!replication.UpdateTransform(client, transform)) return;
        Server.RecordMovementTick();
        if (crossedChunk)
        {
            entities.RefreshObserver(client);
            itemDrops.RefreshObserver(client);
        }
    }
    else if (packet.Code == 3 && packet.Data.Length == sizeof(int))
    {
        int targetId = packet.AsType<PlayerIdData>().Id;
        replication.Attack(client, targetId);
        RefreshDeadObserver(targetId);
    }
    else if (packet.Code == CombatProtocol.RequestCode && packet.Data.Length == 6)
    {
        int targetId = BinaryPrimitives.ReadInt32LittleEndian(packet.Data.AsSpan(2));
        replication.Combat(client, packet.Data[0], packet.Data[1], targetId, inventory);
        RefreshDeadObserver(targetId);
    }
    else if (packet.Code == CombatProtocol.PredictedShotCode && packet.Data.Length == 10)
    {
        int targetId = BinaryPrimitives.ReadInt32LittleEndian(packet.Data.AsSpan(2));
        int id = BinaryPrimitives.ReadInt32LittleEndian(packet.Data.AsSpan(6));
        bool accepted = packet.Data[0] == CombatProtocol.Shoot &&
            replication.Combat(client, packet.Data[0], packet.Data[1],
                targetId, inventory, id);
        if (!accepted)
        {
            var result = new byte[5];
            BinaryPrimitives.WriteInt32LittleEndian(result, id);
            try { client.Stream.SendPacket(new(CombatProtocol.ShotResultCode, result)); }
            catch (IOException exception) { Console.Error.WriteLine($"Shot response failed: {exception.Message}"); }
            catch (ObjectDisposedException exception) { Console.Error.WriteLine($"Shot response failed: {exception.Message}"); }
        }
        RefreshDeadObserver(targetId);
    }
    else if (packet.Code == 4 && packet.Data.Length == 0)
    {
        replication.Land(client);
        entities.RefreshObserver(client);
        itemDrops.RefreshObserver(client);
    }
    else if (packet.Code == 5 && packet.Data.Length == 0)
    {
        replication.Respawn(client);
        entities.RefreshObserver(client);
        itemDrops.RefreshObserver(client);
    }
    else if (packet.Code == 6 && packet.Data.Length == sizeof(int))
        replication.AcknowledgeCorrection(client, packet.AsType<PlayerIdData>().Id);
    else
        Console.WriteLine($"Invalid packet {packet.Code} from connection {client.Id}.");
};

// Start server
blocks.StartFlow();
itemDrops.Start();
try { Server.Start(); }
finally { itemDrops.Stop(); blocks.StopFlow(); }