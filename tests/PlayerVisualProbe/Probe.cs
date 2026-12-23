using System.Net;
using System.Net.Sockets;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server;
using ModForge.Server.Model;

var directory = Path.Combine(Path.GetTempPath(), "modforge-visual-" + Guid.NewGuid());
Directory.CreateDirectory(directory);
try
{
    var factory = new DbFactory(Path.Combine(directory, "data.db"));
    var geometry = new WorldGeometry(factory, new EmptyWorld());
    var replication = new PlayerReplication(factory, geometry);
    Server.Inventory = new InventoryService(factory, geometry);
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    var clients = new List<TcpClient>();
    NetworkPlayer Connect(string name, float x, float y = 0)
    {
        var client = new TcpClient();
        client.Connect((IPEndPoint)listener.LocalEndpoint);
        clients.Add(client);
        var player = new NetworkPlayer(listener.AcceptTcpClient());
        using var context = factory.CreateDbContext();
        player.Player = context.Players.Add(new Player { Username = name, PositionX = x, PositionY = y, Health = 20 }).Entity;
        context.SaveChanges();
        player.Transform = new PlayerTransformData { PositionX = x, PositionY = y };
        player.HasTransform = true;
        Server.Players.TryAdd(player, 0);
        return player;
    }

    var observer = Connect("Observer", 0);
    var target = Connect("Target", 32);
    var far = Connect("Far", 48);
    using (var context = factory.CreateDbContext())
    {
        context.Players.Add(new Player { Username = "Sleeper", PositionX = 48, Health = 20 });
        context.SaveChanges();
    }
    var observerStream = clients[0].GetStream();
    var targetStream = clients[1].GetStream();
    observerStream.ReadTimeout = targetStream.ReadTimeout = 5000;
    replication.RefreshVisibility();
    Check(observer.RenderDistance == WorldSettings.MinProtocolDistance && observer.VisiblePlayers.Contains(target.Id) &&
        !observer.VisiblePlayers.Contains(far.Id) && observer.VisibleSleepers.Count == 0, "default range");
    replication.UpdateRenderDistance(observer, 3);
    Check(observer.VisiblePlayers.Contains(far.Id) && observer.VisibleSleepers.Count == 1, "expanded range");
    target.Transform.PositionY = 48;
    replication.RefreshVisibility();
    Check(observer.VisiblePlayers.Contains(target.Id), "vertical range boundary");
    target.Transform.PositionY = 64;
    replication.RefreshVisibility();
    Check(!observer.VisiblePlayers.Contains(target.Id), "vertical range exclusion");
    target.Transform.PositionY = -48;
    replication.RefreshVisibility();
    Check(observer.VisiblePlayers.Contains(target.Id), "negative vertical range boundary");
    target.Transform.PositionY = 0;
    replication.UpdateRenderDistance(observer, 1000);
    Check(observer.RenderDistance == WorldSettings.MaxRenderDistance && observer.VisiblePlayers.Contains(target.Id), "maximum range");
    replication.UpdateRenderDistance(observer, -1);
    Check(observer.RenderDistance == WorldSettings.MinProtocolDistance && !observer.VisiblePlayers.Contains(far.Id), "range removal");

    Check(replication.UpdateSelectedHotbarSlot(target, 3), "sword selection");
    Check(!replication.UpdateSelectedHotbarSlot(target, 10) && target.SelectedHotbarSlot == 3, "invalid slot");
    Check(replication.HandleSelectedHotbarPacket(target, new NetworkPacket(PlayerVisualProtocol.SelectHotbarSlot, [4, 5])) &&
        target.SelectedHotbarSlot == 3, "malformed selection packet");
    Check(!replication.HandleSelectedHotbarPacket(target, new NetworkPacket(99, [4])), "unrelated packet");
    Check(ReceiveState(observerStream, target.Id, CombatProtocol.Sword), "authoritative sword state");
    Check(Server.Inventory.SetSlot(target.Player!.Id, 3, new InventorySlot(CombatProtocol.Bow, 1)), "inventory mutation");
    replication.NotifyInventoryChanged(target);
    Check(ReceiveState(observerStream, target.Id, CombatProtocol.Bow), "inventory refresh");
    Check(replication.UpdateSelectedHotbarSlot(target, 9), "empty selection");
    Check(ReceiveState(observerStream, target.Id, ""), "empty item state");

    target.Transform.PositionX = 0;
    target.Transform.PositionZ = -32;
    replication.RefreshVisibility();
    replication.Attack(observer, target.Id);
    Check(target.Stats.Get<int>("Health").Value == 20, "visibility must not extend attack range");
    target.Transform.PositionZ = -4;
    replication.RefreshVisibility();
    replication.Attack(observer, target.Id);
    Check(ReceiveHit(observerStream, target.Id) && ReceiveHit(targetStream, 0), "hit event observers and self");
    Check(target.Stats.Get<int>("Health").Value == 16, "combat damage applied");
    replication.Damage(target, 16);
    Check(ReceiveHit(observerStream, target.Id) && ReceiveHit(targetStream, 0), "fatal hit event");
    Check(!observer.VisiblePlayers.Contains(target.Id), "dead target removed");
    foreach (var player in Server.Players.Keys) player.Client.Dispose();
    foreach (var client in clients) client.Dispose();
    Server.Players.Clear();
    Console.WriteLine("Player visual probe passed.");
}
finally
{
    Directory.Delete(directory, true);
}

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static bool ReceiveState(NetworkStream stream, int id, string item)
{
    for (int count = 0; count < 100; count++)
    {
        var packet = stream.HandlePacket();
        if (packet == null) return false;
        if (packet.Code != 2) continue;
        var state = packet.AsType<PlayerStateData>();
        if (state.Id == id && state.HeldItemId == item) return true;
    }
    return false;
}

static bool ReceiveHit(NetworkStream stream, int id)
{
    for (int count = 0; count < 100; count++)
    {
        var packet = stream.HandlePacket();
        if (packet == null) return false;
        if (packet.Code == PlayerVisualProtocol.HitEvent && packet.AsType<PlayerIdData>().Id == id) return true;
    }
    return false;
}

sealed class EmptyWorld : WorldGen
{
    public override List<Block> GetChunkBlocks(int x, int y, int z) => [];
}