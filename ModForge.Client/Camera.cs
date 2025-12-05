using Microsoft.Xna.Framework;

namespace ModForge.Client;

public class Camera(ModForge modForge) : GameComponent(modForge)
{
    public Vector3 Position { get; set; }

    public Quaternion Rotation { get; set; }
}