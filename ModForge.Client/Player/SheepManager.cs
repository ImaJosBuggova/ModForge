using System;
using System.Collections.Generic;
using ModForge.Client.Scenes;
using ModForge.Core.Network;

namespace ModForge.Client.Player;

public sealed class SheepManager(GameScene scene)
{
    private readonly Dictionary<long, SheepRenderer> sheep = new();

    public bool Process(NetworkPacket packet)
    {
        if (packet.Code == EntityProtocol.State)
        {
            if (packet.Data.Length != sizeof(long) + sizeof(byte) + 3 * sizeof(float)) return true;
            var state = packet.AsType<EntityStateData>();
            if (state.Id <= 0 || state.Kind != EntityProtocol.Sheep ||
                !ValidCoordinate(state.PositionX) || !ValidCoordinate(state.PositionY) || !ValidCoordinate(state.PositionZ)) return true;
            if (sheep.TryGetValue(state.Id, out var existing)) existing.Apply(state);
            else
            {
                var entity = new SheepRenderer(scene, state);
                sheep.Add(state.Id, entity);
                scene.Add(entity);
            }
            return true;
        }
        if (packet.Code == EntityProtocol.Removal)
        {
            if (packet.Data.Length != sizeof(long)) return true;
            long id = packet.AsType<EntityRemovalData>().Id;
            if (sheep.Remove(id, out var entity)) scene.Remove(entity);
            return true;
        }
        return false;
    }

    public void Clear()
    {
        foreach (var entity in sheep.Values) scene.Remove(entity);
        sheep.Clear();
    }

    private static bool ValidCoordinate(float value) => float.IsFinite(value) && Math.Abs(value) <= EntityProtocol.WorldLimit;
}