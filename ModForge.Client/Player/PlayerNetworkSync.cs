using System;
using Microsoft.Xna.Framework;
using ModForge.Client.Scenes;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Client.Entities;

public class PlayerNetworkSync(Player player) : GameObject(player)
{
    public new Player Parent => (Player)base.Parent;
    public GameScene Scene => (GameScene)Parent.Parent;
    
    Vector3 _lastPosition;
    float _lastPitch;
    float _lastYaw;
    bool _sentTransform;
    float _timer;

    public void Reset(Vector3 position, Quaternion rotation)
    {
        _lastPosition = position;
        _lastPitch = rotation.X;
        _lastYaw = rotation.Y;
        _sentTransform = true;
        _timer = 0;
    }

    public void EnsurePath(Vector3 beforeMovement)
    {
        if (_sentTransform && !Parent.Physics.CanFollowServerPath(_lastPosition, Parent.Position))
            SendTransform(beforeMovement, Scene.Camera.Rotation, urgent: true);
    }

    public void Update(float delta)
    {
        _timer += delta;

        if (_timer < SendInterval)
            return;

        var rotation = Scene.Camera.Rotation;
        bool moved = !_sentTransform || Parent.Position != _lastPosition ||
            rotation.X != _lastPitch || rotation.Y != _lastYaw;

        if (!moved)
            return;

        SendTransform(Parent.Position, rotation);
    }

    public void SendTransform(Vector3 position, Quaternion rotation) => SendTransform(position, rotation, urgent: false);

    private void SendTransform(Vector3 position, Quaternion rotation, bool urgent)
    {
        if (!urgent && _timer < SendInterval) return;
        if (_sentTransform && position == _lastPosition && rotation.X == _lastPitch && rotation.Y == _lastYaw)
            return;
        if (Client.TrySend(new(2, new PlayerTransformData
        {
            PositionX = position.X,
            PositionY = position.Y,
            PositionZ = position.Z,
            RotationX = rotation.X,
            RotationY = rotation.Y
        }.Serialize())))
        {
            Reset(position, rotation);
        }
    }

    private float SendInterval =>
        1f / Math.Min(GameSettings.Current.MaxClientUps, Scene.ServerTicksPerSecond);
}
