using Microsoft.Xna.Framework;
using ModForge.Client.Scenes;

namespace ModForge.Client.Entities;

public class PlayerMovement
{
    readonly GameScene _scene;
    readonly float _speed;

    public PlayerMovement(GameScene scene, float speed)
    {
        _scene = scene;
        _speed = speed;
    }

    public Vector3 GetHorizontalMovement(float delta, Quaternion cameraRotation)
    {
        Vector3 forward = Vector3.Normalize(new Vector3(
            -(float)System.Math.Sin(cameraRotation.Y),
            0,
            -(float)System.Math.Cos(cameraRotation.Y)
        ));

        Vector3 movement = Vector3.Zero;

        if (_scene.InputManager.IsPressed("MoveForward"))
            movement += forward;
        if (_scene.InputManager.IsPressed("MoveBackward"))
            movement -= forward;
        if (_scene.InputManager.IsPressed("MoveLeft"))
            movement -= Vector3.Normalize(Vector3.Cross(forward, Vector3.Up));
        if (_scene.InputManager.IsPressed("MoveRight"))
            movement += Vector3.Normalize(Vector3.Cross(forward, Vector3.Up));

        if (movement == Vector3.Zero)
            return Vector3.Zero;

        float speed = _scene.InputManager.IsPressed("Sprint") ? _speed * 1.5f : _speed;
        return Vector3.Normalize(movement) * speed * delta;
    }
}
