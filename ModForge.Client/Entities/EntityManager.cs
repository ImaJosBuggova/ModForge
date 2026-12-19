using System;
using System.Collections.Generic;
using ModForge.Client.Scenes;
using ModForge.Core.Network;

namespace ModForge.Client.Entities;

public sealed class EntityManager(GameScene scene)
{
    private readonly Dictionary<long, NetworkEntity> entities = new();

    public bool Process(NetworkPacket packet)
    {
        if (packet.Code == EntityProtocol.State)
        {
            if (packet.Data.Length != sizeof(long) + sizeof(byte) + 3 * sizeof(float)) return true;
            var state = packet.AsType<EntityStateData>();
            if (state.Id <= 0 || !ValidCoordinate(state.PositionX) || !ValidCoordinate(state.PositionY) ||
                !ValidCoordinate(state.PositionZ)) return true;
            if (entities.TryGetValue(state.Id, out var existing)) existing.Apply(state);
            else
            {
                var type = ModLoader.ResolveEntityType(state.Kind);
                if (type == null) return true;
                var entity = (NetworkEntity)Activator.CreateInstance(type, scene);
                entity.Apply(state);
                entities.Add(state.Id, entity);
                scene.Add(entity);
            }
            return true;
        }
        if (packet.Code == EntityProtocol.Removal)
        {
            if (packet.Data.Length != sizeof(long)) return true;
            long id = packet.AsType<EntityRemovalData>().Id;
            if (entities.Remove(id, out var entity)) scene.Remove(entity);
            return true;
        }
        return false;
    }

    public void Clear()
    {
        foreach (var entity in entities.Values) scene.Remove(entity);
        entities.Clear();
    }

    private static bool ValidCoordinate(float value) => float.IsFinite(value) && Math.Abs(value) <= EntityProtocol.WorldLimit;
}
