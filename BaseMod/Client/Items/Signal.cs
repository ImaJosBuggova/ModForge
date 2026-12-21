using System;
using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Scenes;

namespace BaseMod.Client;

public sealed class Signal : Item
{
    public override string Id => "base:signal";
    public override string Name => "Position signal";
    public override string Icon => "!";
    public override Color Color => new(151, 59, 49);
    public override void Use(GameScene scene)
    {
        var position = scene.Player.Position;
        string message = FormattableString.Invariant($"Position: {position.X:0}, {position.Y:0}, {position.Z:0}");
        if (!ItemActions.SendChat(message)) scene.Chat.AddMessage("Could not send position signal.");
    }
}
