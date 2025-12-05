using Microsoft.Xna.Framework;

namespace ModForge.Client.BaseTypes;

public class Object3D(Game game) : DrawableGameComponent(game)
{
    public Quaternion Rotation { get; set; }
    public Vector3 Scale { get; set; } = Vector3.One;

    public Matrix World { get; set; } = Matrix.Identity;

    public Vector3 Position
    {
        get => _position;
        set
        {
            _position = value;
            World = Matrix.CreateTranslation(_position);
        }
    }
    Vector3 _position;
}