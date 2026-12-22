using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;

namespace BaseMod.Client;

public sealed class Axe : Item
{
    public override string Id => "base:axe";
    public override string Name => "Axe";
    public override string Icon => "Ax";
    public override Color Color => new(105, 117, 128);
    public override int MaxDurability => 128;
    public override int PredictMiningDamage(Block block) => block is LogBlock or PlanksBlock ? 4 : 1;
    public override IReadOnlyList<ItemPart> Model => Parts;
    private static readonly ItemPart[] Parts =
    [
        new(new(0.09f, 0.72f, 0.09f), new(0, 0.34f, 0), new(105, 72, 43)),
        new(new(0.12f, 0.12f, 0.12f), new(0, 0.65f, 0), new(102, 110, 117)),
        new(new(0.10f, 0.23f, 0.24f), new(0, 0.70f, -0.12f), new(149, 161, 168)),
        new(new(0.07f, 0.34f, 0.08f), new(0, 0.70f, -0.27f), new(210, 220, 222)),
        new(new(0.12f, 0.12f, 0.10f), new(0, 0.70f, 0.08f), new(113, 125, 132))
    ];
    public override void Use(GameScene scene) { }
}
