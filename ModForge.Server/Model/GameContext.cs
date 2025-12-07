using Microsoft.EntityFrameworkCore;

namespace ModForge.Server.Model;

public class GameContext(DbContextOptions<GameContext> options) : DbContext(options)
{
    public DbSet<Player> Players { get; set; }


}