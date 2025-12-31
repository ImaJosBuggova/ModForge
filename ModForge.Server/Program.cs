using System.Text;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server;
using ModForge.Server.Model;

// TODO: get arguments for port & save directory

// TODO: Load mods (Directory.CreateDirectory("Mods"); ...)

var saveDir = Startup.SelectOrCreateSave();

var dbFactory = new DbFactory(Path.Combine(saveDir.FullName, "data.db"));

var worldGenTypeStr = Path.GetFileNameWithoutExtension(saveDir.GetFiles("*.worldgen").FirstOrDefault()?.Name);
var worldGen = (WorldGen)Activator.CreateInstance(Type.GetType(worldGenTypeStr!)!)!;

Server.PacketReceived += (sender, packet) =>
{
    var client = (NetworkPlayer?)sender;
    if(client == null) return;

    if(packet.Code == 0) // LOGIN MSG
    {
        var username = Encoding.UTF8.GetString(packet.Data);
        using var ctx = dbFactory.CreateDbContext();
        var player = ctx.Players.FirstOrDefault(x => x.Username == username);
        
        if(player == null)
        {
            player = ctx.Players.Add(new Player() { Username = username }).Entity;
            ctx.SaveChanges();
        }
        client.Player = player;
        foreach(var np in Server.Players.Where(x => x.Connected))
            np.Stream.SendPacket(new (0, Encoding.UTF8.GetBytes($"{player.Username} joined the game")));
        Console.WriteLine($"{player.Username} joined the game");
    }
    else if (packet.Code == 1) // GET CHUNK
    {
        if(client.Player == null) return;
        using var ctx = dbFactory.CreateDbContext();
        var center = client.Player.GetChunkPosition(16);
        var chunkRange = 1;
        
        var request = new ChunkRequestData();
        request.Deserialize(packet.Data);
        int realX = request.X - 128 + (int)center.X;
        int realY = request.Y - 128 + (int)center.Y;
        int realZ = request.Z - 128 + (int)center.Z;
        if(Math.Abs(realX) > chunkRange || Math.Abs(realY) > chunkRange || Math.Abs(realZ) > chunkRange) return;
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
        if(blockData.Count == 0) return;
        //Console.WriteLine($"Sending chunk {chunk.X}, {chunk.Y}, {chunk.Z} with {blockData.Count} blocks to {client.Player.Username}");
        client.Stream.SendPacket(new (1, new ChunkData
        {
            X = request.X,
            Y = request.Y,
            Z = request.Z,
            Size = 16,
            Blocks = [.. blockData],
            TypeSet = [.. typeList]
        }.Serialize()));
    }
    else if(packet.Code == 2)
    {
        if(client.Player == null) return;
        using var ctx = dbFactory.CreateDbContext();
        var transform = new PlayerTransformData();
        transform.Deserialize(packet.Data);
        var player = ctx.Players.Find(client.Player.Id);
        if(player == null) return;
        player.PositionX = transform.PositionX;
        player.PositionY = transform.PositionY;
        player.PositionZ = transform.PositionZ;
        player.RotationX = transform.RotationX;
        player.RotationY = transform.RotationY;
        ctx.SaveChanges();
        client.Player = player;
        Console.WriteLine($"{player.Username} > P: {player.PositionX:N2} {player.PositionY:N2} {player.PositionZ:N2} R: {player.RotationX:N2} {player.RotationY:N2}");
    }
};

// Start server
Server.Start();