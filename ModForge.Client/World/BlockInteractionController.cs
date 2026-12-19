using System;
using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Entities;
using PlayerEntity = ModForge.Client.Entities.Player;
using ModForge.Client.Scenes;
using ModForge.Core.Network;

namespace ModForge.Client.World;

public static class BlockInteractionController
{
    public static bool Process(NetworkPacket packet, Action<BlockInteractionUpdate> apply)
    {
        if (packet.Code != BlockInteractionProtocol.UpdateCode) return false;
        if (BlockInteractionProtocol.TryReadUpdate(packet.Data, out var update)) apply(update);
        return true;
    }

    public static bool HandleInput(GameScene scene, bool hit, bool use, bool playerTargeted)
    {
        if ((!hit && !use) || playerTargeted || scene.Player.SelectedBlock is not { } block ||
            scene.Inventory.Own == null || !scene.HasInitialState || scene.Player.IsDead || scene.IsPaused) return false;
        int slot = scene.PlayerHUD.SelectedSlot;
        if (!hit && !BlockItems.IsBlock(scene.Inventory.ItemAt(slot))) return false;
        var ray = new Ray(scene.Camera.Position, scene.Camera.Forward);
        if (!Face(ray, block.BoundingBox, out byte face)) return false;
        var position = block.Position;
        var request = new BlockInteractionRequest(hit ? BlockInteractionProtocol.Mine : BlockInteractionProtocol.Place,
            (int)position.X, (int)position.Y, (int)position.Z, face, (byte)slot);
        PlayerNetworkSync.SendTransform(scene.Player.Position, scene.Camera.Rotation);
        return Client.TrySend(new(BlockInteractionProtocol.RequestCode, BlockInteractionProtocol.WriteRequest(request)));
    }

    private static bool Face(Ray ray, BoundingBox box, out byte face)
    {
        float near = 0, far = PlayerEntity.MaxBlockSelectDistance;
        int selected = -1;
        for (int axis = 0; axis < 3; axis++)
        {
            float origin = axis == 0 ? ray.Position.X : axis == 1 ? ray.Position.Y : ray.Position.Z;
            float direction = axis == 0 ? ray.Direction.X : axis == 1 ? ray.Direction.Y : ray.Direction.Z;
            float min = axis == 0 ? box.Min.X : axis == 1 ? box.Min.Y : box.Min.Z;
            float max = axis == 0 ? box.Max.X : axis == 1 ? box.Max.Y : box.Max.Z;
            if (Math.Abs(direction) < 0.000001f)
            {
                if (origin < min || origin > max) { face = 0; return false; }
                continue;
            }
            float first = (min - origin) / direction, second = (max - origin) / direction;
            float entry = Math.Min(first, second);
            if (entry > near) { near = entry; selected = axis * 2 + (first > second ? 1 : 0); }
            far = Math.Min(far, Math.Max(first, second));
            if (near > far) { face = 0; return false; }
        }
        face = (byte)Math.Max(selected, 0);
        return selected >= 0;
    }
}