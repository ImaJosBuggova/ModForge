using Microsoft.EntityFrameworkCore;

namespace ModForge.Server.Model;

public class GameContext : DbContext
{
    public WorldGen WorldGenerator { get; set; }

    public GameContext(WorldGen worldGen)
    {
        WorldGenerator = worldGen;
    }
}