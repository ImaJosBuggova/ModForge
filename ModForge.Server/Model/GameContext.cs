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
        modelBuilder.Entity<Chunk>().HasIndex(chunk => new { chunk.X, chunk.Y, chunk.Z })
            .HasDatabaseName("IX_Chunks_X_Y_Z");
        modelBuilder.Entity<Block>().HasIndex("ChunkId", nameof(Block.X), nameof(Block.Y), nameof(Block.Z))
            .HasDatabaseName("IX_Blocks_ChunkId_X_Y_Z");
        modelBuilder.Entity<Block>().HasIndex("ChunkId", nameof(Block.Type))
            .HasDatabaseName("IX_Blocks_ChunkId_Type");
    }
}