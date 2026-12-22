using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Scenes;

namespace BaseMod.Client;

public sealed class Stick : Item
{
    public override string Id => "base:stick";
    public override string Name => "Stick";
    public override string Icon => "S";
    public override Color Color => new(133, 91, 52);
    public override IReadOnlyList<ItemPart> Model => [new(new(0.08f, 0.7f, 0.08f), new(0, 0.35f, 0), Color)];
    public override void Use(GameScene scene) { }
}
