using Microsoft.Xna.Framework;

namespace ModForge.Client.BaseTypes;

public class Object2D(Game game) : DrawableGameComponent(game)
{
    public Rectangle Bounds { get; set; }
}