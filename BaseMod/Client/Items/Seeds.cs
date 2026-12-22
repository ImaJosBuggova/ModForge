using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Scenes;

namespace BaseMod.Client;

public sealed class Seeds : Item
{
    public override string Id => "base:seeds";
    public override string Name => "Seeds";
    public override string Icon => "Sd";
    public override Color Color => new(149, 166, 69);
    public override IReadOnlyList<ItemPart> Model => Parts;
    private static readonly ItemPart[] Parts =
    [
        new(new(0.12f, 0.17f, 0.10f), new(-0.08f, 0.10f, 0), new(145, 159, 64), 0.35f),
        new(new(0.10f, 0.15f, 0.09f), new(0.08f, 0.10f, 0.03f), new(182, 170, 83), -0.3f),
        new(new(0.10f, 0.14f, 0.09f), new(0, 0.23f, -0.03f), new(119, 142, 55), 0.15f)
    ];
    public override void Use(GameScene scene) { }
}
