using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Scenes;

namespace BaseMod.Client;

public sealed class Sword : Item
{
    public override string Id => "base:sword";
    public override string Name => "Sword";
    public override string Icon => "S";
    public override int MaxDurability => 100;
    public override Color Color => new(105, 117, 128);
    public override Matrix HeldRotation => Matrix.CreateRotationY(MathHelper.PiOver2);
    public override IReadOnlyList<ItemPart> Model => Parts;
    private static readonly ItemPart[] Parts =
    [
        new(new(0.09f, 0.28f, 0.09f), new(0, 0.12f, 0), new(99, 69, 45)),
        new(new(0.13f, 0.07f, 0.11f), new(0, -0.03f, 0), new(142, 116, 65)),
        new(new(0.35f, 0.07f, 0.13f), new(0, 0.28f, 0), new(122, 132, 138)),
        new(new(0.17f, 0.54f, 0.07f), new(0, 0.58f, 0), new(187, 200, 206)),
        new(new(0.10f, 0.12f, 0.06f), new(0, 0.91f, 0), new(220, 228, 230)),
        new(new(0.025f, 0.48f, 0.075f), new(0.045f, 0.58f, 0), new(220, 228, 230))
    ];
    public override void Use(GameScene scene) { }
}
