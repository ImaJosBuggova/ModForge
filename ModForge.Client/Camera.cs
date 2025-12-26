using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace ModForge.Client;

public class Camera : IGameComponent //, IUpdateable // GameComponent(modForge)
{
    public Vector3 Position
    {
        get => _position;
        set
        {
            _position = value;
            updateViewMatrix();
        }
    }
    Vector3 _position = new (0, 2, 0);

    public Quaternion Rotation
    { 
        get => _rotation;
        set
        {
            _rotation = value;
            updateViewMatrix();
        }
    }
    Quaternion _rotation;

    public float FieldOfView
    {
        get => _fieldOfView;
        set
        {
            _fieldOfView = value;
            updateProjectionMatrix();
        }
    }
    float _fieldOfView = MathHelper.ToRadians(45f);

    public float AspectRatio
    {
        get => _fieldOfView;
        set
        {
            _aspectRatio = value;
            updateProjectionMatrix();
        }
    }
    float _aspectRatio = 16f / 9f;

    public Vector3 Forward { get; private set; }
    public Matrix View { get; private set; }
    public Matrix Projection { get; private set; }

    public bool Enabled { get; set; } = true;

    public int UpdateOrder { get; set; }

    public event EventHandler<EventArgs> EnabledChanged;
    public event EventHandler<EventArgs> UpdateOrderChanged;

    public void Initialize()
    {
        updateViewMatrix();
        updateProjectionMatrix();
    }

    void updateProjectionMatrix()
    {
        Projection = Matrix.CreatePerspectiveFieldOfView(
            _fieldOfView,
            _aspectRatio,
            0.1f,
            100f
        );
    }

    void updateViewMatrix()
    {
        Forward = Vector3.Transform(Vector3.Forward, Matrix.CreateFromYawPitchRoll(Rotation.Y, Rotation.X, 0f));
        View = Matrix.CreateLookAt(Position, Position + Forward, Vector3.Up);
    }
}