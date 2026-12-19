using Microsoft.Xna.Framework;
using ModForge.Client.Scenes;
using ModForge.Core.Network;

namespace ModForge.Client.Entities;

public abstract class Entity(GameScene scene) : Object3D(scene)
{
    protected GameScene Scene { get; } = scene;
    public abstract BoundingBox Bounds { get; }
}

// Server-controlled entities that mods can add; resolved by Kind through reflection.
public abstract class NetworkEntity(GameScene scene) : Entity(scene)
{
    public long Id { get; protected set; }
    public abstract byte Kind { get; }

    public virtual void Apply(EntityStateData data)
    {
        Id = data.Id;
        Position = new(data.PositionX, data.PositionY, data.PositionZ);
    }
}
