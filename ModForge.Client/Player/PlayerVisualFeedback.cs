using System;
using System.Collections.Generic;
using ModForge.Core.Network;

namespace ModForge.Client.Entities;

public sealed class PlayerVisualFeedback
{
    private int sentSlot = -1;

    public float LocalHitRemaining { get; private set; }

    public void Update(float deltaSeconds) => LocalHitRemaining = Math.Max(0, LocalHitRemaining - Math.Max(0, deltaSeconds));

    public void UpdateSelectedSlot(int slot)
    {
        if (slot < 0 || slot >= 10 || slot == sentSlot) return;
        if (Client.TrySend(new NetworkPacket(PlayerVisualProtocol.SelectHotbarSlot, [(byte)slot]))) sentSlot = slot;
    }

    public bool Process(NetworkPacket packet, IReadOnlyDictionary<int, RemotePlayer> players)
    {
        if (packet.Code != PlayerVisualProtocol.HitEvent) return false;
        if (packet.Data.Length != sizeof(int)) return true;
        int id = packet.AsType<PlayerIdData>().Id;
        if (id == 0) LocalHitRemaining = 0.3f;
        else if (players.TryGetValue(id, out var remote)) remote.ShowHit();
        return true;
    }
}