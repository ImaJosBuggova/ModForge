using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Scenes;

namespace BaseMod.Client;

public sealed class Bow : Item
{
    public override string Id => "base:bow";
    public override string Name => "Bow";
    public override string Icon => "B";
    public override Color Color => new(131, 92, 54);
    public override Matrix HeldRotation => Matrix.CreateRotationY(MathHelper.PiOver2);
    public override IReadOnlyList<ItemPart> Model => Parts;
    private static readonly ItemPart[] Parts =
    [
        new(new(0.10f, 0.22f, 0.11f), new(0, 0.35f, 0), new(106, 69, 40)),
        new(new(0.08f, 0.26f, 0.09f), new(-0.045f, 0.58f, 0), new(151, 105, 63), 0.36f),
        new(new(0.065f, 0.33f, 0.08f), new(-0.175f, 0.84f, 0), new(151, 105, 63), 0.55f),
        new(new(0.08f, 0.26f, 0.09f), new(-0.045f, 0.12f, 0), new(151, 105, 63), -0.36f),
        new(new(0.065f, 0.33f, 0.08f), new(-0.175f, -0.14f, 0), new(151, 105, 63), -0.55f),
        new(new(0.025f, 1.26f, 0.025f), new(-0.26f, 0.35f, 0), new(220, 216, 199))
    ];
    public override void Use(GameScene scene) { }
}
