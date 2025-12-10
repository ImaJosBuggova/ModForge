using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace ModForge.Client;

public class Camera(ModForge modForge) : GameComponent(modForge)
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
    Vector3 _position = new Vector3(0, 2, 0);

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

    public Matrix View { get; private set; }
    public Matrix Projection { get; private set; }

    private float _moveSpeed = 5f;
    private float _mouseSensitivity = 0.003f;

    public override void Initialize()
    {
        updateViewMatrix();
        updateProjectionMatrix();
    }

    public override void Update(GameTime gameTime)
    {
        var kb = Keyboard.GetState();
        float delta = (float)gameTime.ElapsedGameTime.TotalSeconds;
        
        // Movement
        Vector3 forward = Vector3.Normalize(new Vector3(
            -(float)System.Math.Sin(Rotation.Y),
            0,
            -(float)System.Math.Cos(Rotation.Y)
        ));

        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.Up));

        if (kb.IsKeyDown(Keys.W))
            Position += forward * _moveSpeed * delta;
        if (kb.IsKeyDown(Keys.S))
            Position -= forward * _moveSpeed * delta;
        if (kb.IsKeyDown(Keys.A))
            Position -= right * _moveSpeed * delta;
        if (kb.IsKeyDown(Keys.D))
            Position += right * _moveSpeed * delta;
        if (kb.IsKeyDown(Keys.Space))
            Position += Vector3.Up * _moveSpeed * delta;
        if (kb.IsKeyDown(Keys.LeftShift))
            Position -= Vector3.Up * _moveSpeed * delta;
    }

    public void ApplyMouseDelta(int dx, int dy)
    {
        Rotation = new Quaternion(MathHelper.Clamp(
            Rotation.X - (dy * _mouseSensitivity), -MathHelper.PiOver2 + 0.01f, MathHelper.PiOver2 - 0.01f), 
            Rotation.Y - (dx * _mouseSensitivity), 
            Rotation.Z, 
            Rotation.W
        );
    }

    void updateProjectionMatrix()
    {
        Projection = Matrix.CreatePerspectiveFieldOfView(
            _fieldOfView,
            modForge.GraphicsDevice.Viewport.AspectRatio,
            0.1f,
            100f
        );
    }

    void updateViewMatrix()
    {
        Matrix rotationMatrix = Matrix.CreateFromYawPitchRoll(Rotation.Y, Rotation.X, 0f);

        Vector3 forward = Vector3.Transform(Vector3.Forward, rotationMatrix);

        View = Matrix.CreateLookAt(
            Position,
            Position + forward,
            Vector3.Up
        );
        // View = Matrix.CreateLookAt(
        //     Position, 
        //     Position + Vector3.Transform(Vector3.Forward, Matrix.CreateFromYawPitchRoll(Rotation.Y, Rotation.X, 0f)), 
        //     Vector3.Up
        // );
    }
}