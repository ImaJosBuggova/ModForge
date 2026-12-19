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
var worldGenTypeStr = Path.GetFileNameWithoutExtension(saveDir.GetFiles("*.worldgen").FirstOrDefault()?.Name);
var worldGenType = ModLoader.WorldGenerators().FirstOrDefault(type => type.FullName == worldGenTypeStr)
    ?? throw new InvalidOperationException($"World generator '{worldGenTypeStr}' was not found. Install its server mod in Mods.");
var worldGen = (WorldGen)Activator.CreateInstance(worldGenType)!;
var geometry = new WorldGeometry(dbFactory, worldGen);
var replication = new PlayerReplication(dbFactory, geometry);
var inventory = new InventoryService(dbFactory, geometry);
Server.Inventory = inventory;
inventory.InventoryChanged += replication.NotifyInventoryChanged;
var blocks = new BlockInteractionService(dbFactory, worldGen, inventory,
    BlockRegistry.Create(ModLoader.LoadedAssemblies), geometry.Invalidate);
var entities = new EntityService(dbFactory, geometry, ModLoader.LoadedAssemblies);
Server.Commands.RegisterEntities(entities, replication.Teleport);
Server.PlayerDisconnected += _ => replication.RefreshVisibility();
Server.PlayerDisconnected += entities.ForgetObserver;

Server.PacketReceived += (sender, packet) =>
{
    var client = (NetworkPlayer?)sender;
    if(client == null) return;
    if (blocks.HandlePacket(client, packet)) return;
    if (replication.HandleSelectedHotbarPacket(client, packet)) return;
    if (packet.Code == 15)
    {
        if (packet.Data.Length == 1 && client.Player != null)
        {
            replication.UpdateRenderDistance(client, packet.Data[0]);
            entities.RefreshObserver(client);
        }
        return;
    }
    if (inventory.HandlePacket(client, packet)) return;

    if(packet.Code == 0) // LOGIN MSG
    {
        bool newLogin = client.Player == null;
        replication.Login(client, Encoding.UTF8.GetString(packet.Data));
        if (newLogin && client.Player != null && client.Connected)
        {
            Server.Weather.SendTo(client);
            inventory.SendInitial(client);
            entities.RefreshObserver(client);
        }
    }
    else if (packet.Code == ChatProtocol.ClientMessage)
        Server.Commands.HandleMessage(client, packet.Data);
    else if (packet.Code == 1) // GET CHUNK
    {
        if(client.Player == null) return;
        if (packet.Data.Length != 3 * sizeof(int))
        {
            Console.WriteLine($"Invalid chunk request from {client.Player.Username}.");
            return;
        }
        using var ctx = dbFactory.CreateDbContext();
        var center = client.Player.GetChunkPosition(WorldSettings.ChunkSize);
        
        var request = new ChunkRequestData();
        request.Deserialize(packet.Data);
        int realX = request.X;
        int realY = request.Y;
        int realZ = request.Z;
          if(Math.Abs((double)realX - center.X) > WorldSettings.MaxRenderDistance ||
              Math.Abs((double)realY - center.Y) > WorldSettings.VerticalChunkRange ||
              Math.Abs((double)realZ - center.Z) > WorldSettings.MaxRenderDistance) return;
        var chunk = ctx.Chunks.FirstOrDefault(x => x.X == realX && x.Y == realY && x.Z == realZ);
        if(chunk == null)
        {
            chunk = ctx.Chunks.Add(new Chunk()
            {
                X = realX,
                Y = realY,
                Z = realZ,
                Blocks = worldGen.GetChunkBlocks(realX, realY, realZ)
            }).Entity;
            ctx.SaveChanges();
        }
        
        var typeList = new List<string>();
        var blockData = new List<BlockData>();
        
        foreach(var block in chunk.Blocks.Where(x => x.Surface))
        {
            int typeid = typeList.IndexOf(block.Type);
            if(typeid == -1)
            {
                typeList.Add(block.Type);
                typeid = typeList.Count - 1;
            }
            blockData.Add(new()
            {
                X = block.X,
                Y = block.Y,
                Z = block.Z,
                T = (byte)typeid
            });
        }
        //Console.WriteLine($"Sending chunk {chunk.X}, {chunk.Y}, {chunk.Z} with {blockData.Count} blocks to {client.Player.Username}");
        client.Stream.SendPacket(new (1, new ChunkData
        {
            X = realX,
            Y = realY,
            Z = realZ,
            Size = 16,
            Blocks = [.. blockData],
            TypeSet = [.. typeList]
        }.Serialize()));
        blocks.ChunkSent(client, realX, realY, realZ);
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
        replication.UpdateTransform(client, transform);
        entities.RefreshObserver(client);
    }
    else if (packet.Code == 3 && packet.Data.Length == sizeof(int))
    {
        replication.Attack(client, packet.AsType<PlayerIdData>().Id);
        entities.RefreshAll();
    }
    else if (packet.Code == CombatProtocol.RequestCode && packet.Data.Length == 6)
    {
        replication.Combat(client, packet.Data[0], packet.Data[1], BinaryPrimitives.ReadInt32LittleEndian(packet.Data.AsSpan(2)), inventory);
        entities.RefreshAll();
    }
    else if (packet.Code == 4 && packet.Data.Length == 0)
    {
        replication.Land(client);
        entities.RefreshObserver(client);
    }
    else if (packet.Code == 5 && packet.Data.Length == 0)
    {
        replication.Respawn(client);
        entities.RefreshObserver(client);
    }
    else if (packet.Code == 6 && packet.Data.Length == sizeof(int))
        replication.AcknowledgeCorrection(client, packet.AsType<PlayerIdData>().Id);
    else
        Console.WriteLine($"Invalid packet {packet.Code} from connection {client.Id}.");
};

// Start server
Server.Start();