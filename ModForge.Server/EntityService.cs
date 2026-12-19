using System.Numerics;
using Microsoft.EntityFrameworkCore;
using ModForge.Core;
using ModForge.Core.Network;
using ModForge.Server.Entities;
using ModForge.Server.Model;

namespace ModForge.Server;

public sealed class EntityService
{
    public const int MaxEntities = 10_000;
    private readonly DbFactory dbFactory;
    private readonly WorldGeometry geometry;
    private readonly Dictionary<byte, Entity> kinds;
    private readonly Dictionary<long, EntityStateData> entities = new();
    private readonly Dictionary<NetworkPlayer, HashSet<long>> visible = new();

    public Func<NetworkPlayer, int> RenderDistance { get; set; } = observer => observer.RenderDistance;

    public EntityService(DbFactory dbFactory, WorldGeometry geometry, IEnumerable<System.Reflection.Assembly> assemblies)
    {
        kinds = Entity.Discover(assemblies);
        this.dbFactory = dbFactory;
        this.geometry = geometry;
        using var context = dbFactory.CreateDbContext();
        using var connection = context.Database.GetDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS WorldEntities (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Kind INTEGER NOT NULL,
                X REAL NOT NULL, Y REAL NOT NULL, Z REAL NOT NULL
            )
            """;
        command.ExecuteNonQuery();
        command.CommandText = "SELECT Id, Kind, X, Y, Z FROM WorldEntities ORDER BY Id LIMIT " + MaxEntities;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            long id = reader.GetInt64(0);
            long kind = reader.GetInt64(1);
            double x = reader.GetDouble(2), y = reader.GetDouble(3), z = reader.GetDouble(4);
            if (id <= 0 || !kinds.ContainsKey((byte)kind) || !ValidCoordinate(x) || !ValidCoordinate(y) || !ValidCoordinate(z)) continue;
            entities.Add(id, new EntityStateData { Id = id, Kind = (byte)kind,
                PositionX = (float)x, PositionY = (float)y, PositionZ = (float)z });
        }
    }

    public bool TryGetKind(string name, out Entity entity)
    {
        entity = kinds.Values.FirstOrDefault(kind => kind.Name.Equals(name, StringComparison.OrdinalIgnoreCase))!;
        return entity != null;
    }

    public IEnumerable<string> Names => kinds.Values.Select(kind => kind.Name);

    public bool Summon(Entity kind, Vector3 position, out string error)
    {
        if (!ValidCoordinate(position.X) || !ValidCoordinate(position.Y) || !ValidCoordinate(position.Z))
        { error = "Invalid position."; return false; }
        if (entities.Count >= MaxEntities) { error = "Entity limit reached."; return false; }
        foreach (var point in kind.CollisionPoints)
            if (geometry.Collides(position + point))
            { error = "Position is obstructed."; return false; }

        using var context = dbFactory.CreateDbContext();
        using var connection = context.Database.GetDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO WorldEntities (Kind, X, Y, Z) VALUES ($kind, $x, $y, $z); SELECT last_insert_rowid();";
        foreach (var (name, value) in new (string, object)[] { ("$kind", kind.Kind),
                     ("$x", position.X), ("$y", position.Y), ("$z", position.Z) })
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }
        long id = Convert.ToInt64(command.ExecuteScalar());
        entities.Add(id, new EntityStateData { Id = id, Kind = kind.Kind,
            PositionX = position.X, PositionY = position.Y, PositionZ = position.Z });
        RefreshAll();
        error = "";
        return true;
    }

    public void RefreshAll()
    {
        foreach (var observer in Server.Players.Keys) RefreshObserver(observer);
    }

    public void RefreshObserver(NetworkPlayer observer)
    {
        if (!observer.Connected || observer.Player == null) { ForgetObserver(observer); return; }
        if (!visible.TryGetValue(observer, out var previous)) visible.Add(observer, previous = new());
        int radius = Math.Clamp(RenderDistance(observer), WorldSettings.MinRenderDistance, WorldSettings.MaxRenderDistance);
        var current = observer.HasTransform && observer.Stats.Get<int>("Health").Value > 0
            ? entities.Values.Where(entity => InRange(observer.Transform, entity, radius)).ToDictionary(entity => entity.Id)
            : new Dictionary<long, EntityStateData>();
        foreach (long id in previous.Except(current.Keys).ToArray())
            if (Send(observer, new(EntityProtocol.Removal, new EntityRemovalData { Id = id }.Serialize()))) previous.Remove(id);
        foreach (var entity in current.Values.Where(entity => !previous.Contains(entity.Id)))
            if (Send(observer, new(EntityProtocol.State, entity.Serialize()))) previous.Add(entity.Id);
    }

    public void ForgetObserver(NetworkPlayer observer) => visible.Remove(observer);

    private static bool ValidCoordinate(double value) => double.IsFinite(value) && Math.Abs(value) <= EntityProtocol.WorldLimit;

    private static bool InRange(PlayerTransformData player, EntityStateData entity, int radius) =>
        Math.Abs(Math.Floor(player.PositionX / (double)WorldSettings.ChunkSize) - Math.Floor(entity.PositionX / (double)WorldSettings.ChunkSize)) <= radius &&
        Math.Abs(Math.Floor(player.PositionY / (double)WorldSettings.ChunkSize) - Math.Floor(entity.PositionY / (double)WorldSettings.ChunkSize)) <= WorldSettings.VerticalChunkRange &&
        Math.Abs(Math.Floor(player.PositionZ / (double)WorldSettings.ChunkSize) - Math.Floor(entity.PositionZ / (double)WorldSettings.ChunkSize)) <= radius;

    private static bool Send(NetworkPlayer observer, NetworkPacket packet)
    {
        try { observer.Stream.SendPacket(packet); return true; }
        catch (IOException) { return false; }
        catch (ObjectDisposedException) { return false; }
    }
}