using Microsoft.EntityFrameworkCore;

namespace ModForge.Server.Model;

public class GameContext(DbContextOptions<GameContext> options) : DbContext(options)
{
    public DbSet<Player> Players { get; set; }

    public DbSet<Chunk> Chunks { get; set; }

    public DbSet<Block> Blocks { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Block>().Property(block => block.Health).HasDefaultValue(20);
    }
}