using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ModForge.Client.Scenes;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Client.Player;

public class PlayerNetworkSync(Player player) : GameObject(player)
{
    public new Player Parent => (Player)base.Parent;
    public GameScene Scene => (GameScene)Game.Scene;
    
    readonly float _interval = 0.1f;

    Vector3 _lastPosition;
    Quaternion _lastRotation;
    float _timer;

    public void Update(float delta)
    {
        _timer += delta;

        if (_timer < _interval)
            return;

        bool moved =
            Vector3.DistanceSquared(Parent.Position, _lastPosition) > 0.0001f ||
            Quaternion.Dot(Scene.Camera.Rotation, _lastRotation) < 0.9999f;

        if (!moved)
            return;

        _timer = 0f;
        _lastPosition = Parent.Position;
        _lastRotation = Scene.Camera.Rotation;

        Client.Stream.SendPacket(new KeyValuePair<byte, byte[]>(2, new PlayerTransformData
        {
            PositionX = Parent.Position.X,
            PositionY = Parent.Position.Y,
            PositionZ = Parent.Position.Z,
            RotationX = Scene.Camera.Rotation.X,
            RotationY = Scene.Camera.Rotation.Y
        }.Serialize()));
    }
}
