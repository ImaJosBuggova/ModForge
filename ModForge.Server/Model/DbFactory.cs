using Microsoft.EntityFrameworkCore;

namespace ModForge.Server.Model;

public class DbFactory : IDbContextFactory<GameContext>
{
    private readonly DbContextOptions<GameContext> _options;

    public DbFactory(string dbPath)
    {
        _options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite($"Data Source={dbPath}")
            .UseLazyLoadingProxies()
            .Options;

        // Ensure DB/schema exists
        using var ctx = CreateDbContext();
        ctx.Database.EnsureCreated();
    }

    public GameContext CreateDbContext()
    {
        return new GameContext(_options);
    }
}
