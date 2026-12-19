using System;
using System.IO;
using Microsoft.Xna.Framework;
using ModForge.Client.Scenes;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Client.Entities;

public class PlayerNetworkSync(Player player) : GameObject(player)
{
    public new Player Parent => (Player)base.Parent;
    public GameScene Scene => (GameScene)Parent.Parent;
    
    const float Interval = 0.1f;

    Vector3 _lastPosition;
    float _lastPitch;
    float _lastYaw;
    bool _sentTransform;
    float _timer;

    public void Update(float delta)
    {
        _timer += delta;

        if (_timer < Interval)
            return;

        var rotation = Scene.Camera.Rotation;
        bool moved = !_sentTransform || Parent.Position != _lastPosition ||
            rotation.X != _lastPitch || rotation.Y != _lastYaw;

        if (!moved)
            return;

        _timer = 0f;
        _lastPosition = Parent.Position;
        _lastPitch = rotation.X;
        _lastYaw = rotation.Y;
        _sentTransform = true;

        SendTransform(Parent.Position, rotation);
    }

    public static void SendTransform(Vector3 position, Quaternion rotation)
    {
        var stream = Client.Stream;
        if (stream == null) return;
        try
        {
            stream.SendPacket(new (2, new PlayerTransformData
            {
                PositionX = position.X,
                PositionY = position.Y,
                PositionZ = position.Z,
                RotationX = rotation.X,
                RotationY = rotation.Y
            }.Serialize()));
        }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
    }
}
