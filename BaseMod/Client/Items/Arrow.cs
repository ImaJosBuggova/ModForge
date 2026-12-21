using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Scenes;

namespace BaseMod.Client;

public sealed class Arrow : Item
{
    public override string Id => "base:arrow";
    public override string Name => "Arrow";
    public override string Icon => "A";
    public override Color Color => new(122, 113, 90);
    public override IReadOnlyList<ItemPart> Model => Parts;
    private static readonly ItemPart[] Parts =
    [
        new(new(0.045f, 0.78f, 0.045f), new(0, 0.39f, 0), new(133, 91, 52)),
        new(new(0.13f, 0.11f, 0.08f), new(0, 0.80f, 0), new(163, 174, 178)),
        new(new(0.07f, 0.08f, 0.06f), new(0, 0.89f, 0), new(209, 218, 219)),
        new(new(0.18f, 0.13f, 0.025f), new(0, 0.11f, 0), new(228, 225, 209)),
        new(new(0.025f, 0.13f, 0.18f), new(0, 0.11f, 0), new(210, 206, 192)),
        new(new(0.07f, 0.05f, 0.07f), new(0, 0.01f, 0), new(99, 69, 45))
    ];
    public override void Use(GameScene scene) { }
}
