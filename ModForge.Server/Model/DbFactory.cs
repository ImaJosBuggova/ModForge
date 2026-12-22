using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace ModForge.Server.Model;

public class DbFactory : IDbContextFactory<GameContext>
{
    private readonly PooledDbContextFactory<GameContext> _factory;

    public DbFactory(string dbPath)
    {
        var options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite($"Data Source={dbPath}")
            .UseLazyLoadingProxies()
            .Options;
        _factory = new PooledDbContextFactory<GameContext>(options, poolSize: 512);

        // Ensure DB/schema exists
        using var ctx = CreateDbContext();
        ctx.Database.EnsureCreated();
        using var connection = ctx.Database.GetDbConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA table_info(Players)";
        bool hasHealth = false;
        using (var reader = command.ExecuteReader())
            while (reader.Read())
                if (reader.GetString(1) == "Health") hasHealth = true;
        if (!hasHealth)
        {
            command.CommandText = "ALTER TABLE Players ADD COLUMN Health INTEGER NOT NULL DEFAULT 20";
            command.ExecuteNonQuery();
        }
        command.CommandText = "PRAGMA table_info(Blocks)";
        bool hasBlockHealth = false;
        using (var reader = command.ExecuteReader())
            while (reader.Read())
                if (reader.GetString(1) == "Health") hasBlockHealth = true;
        if (!hasBlockHealth)
        {
            command.CommandText = "ALTER TABLE Blocks ADD COLUMN Health INTEGER NOT NULL DEFAULT 20";
            command.ExecuteNonQuery();
        }
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS PlayerInventories (
                PlayerId INTEGER NOT NULL PRIMARY KEY,
                FOREIGN KEY (PlayerId) REFERENCES Players (Id) ON DELETE CASCADE
            );
            CREATE TABLE IF NOT EXISTS InventorySlots (
                PlayerId INTEGER NOT NULL,
                Slot INTEGER NOT NULL,
                ItemId TEXT NOT NULL,
                Count INTEGER NOT NULL,
                Durability INTEGER NULL,
                PRIMARY KEY (PlayerId, Slot),
                FOREIGN KEY (PlayerId) REFERENCES PlayerInventories (PlayerId) ON DELETE CASCADE
            );
            """;
        command.ExecuteNonQuery();
        command.CommandText = "PRAGMA table_info(InventorySlots)";
        bool hasDurability = false;
        using (var reader = command.ExecuteReader())
            while (reader.Read())
                if (reader.GetString(1) == "Durability") hasDurability = true;
        if (!hasDurability)
        {
            command.CommandText = "ALTER TABLE InventorySlots ADD COLUMN Durability INTEGER NULL";
            command.ExecuteNonQuery();
        }
        command.CommandText = """
            CREATE INDEX IF NOT EXISTS IX_Chunks_X_Y_Z ON Chunks (X, Y, Z);
            CREATE INDEX IF NOT EXISTS IX_Blocks_ChunkId_X_Y_Z ON Blocks (ChunkId, X, Y, Z);
            CREATE INDEX IF NOT EXISTS IX_Blocks_ChunkId_Type ON Blocks (ChunkId, Type);
            """;
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    public GameContext CreateDbContext()
    {
        return _factory.CreateDbContext();
    }
}
