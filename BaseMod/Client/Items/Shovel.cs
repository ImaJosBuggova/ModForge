using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;

namespace BaseMod.Client;

public sealed class Shovel : Item
{
    public override string Id => "base:shovel";
    public override string Name => "Shovel";
    public override string Icon => "Sh";
    public override int MaxDurability => 100;
    public override int PredictMiningDamage(Block block) =>
        block is DirtBlock or GrassBlock or SandBlock or GravelBlock or SnowBlock ? 4 : 1;
    public override Color Color => new(105, 117, 128);
    public override IReadOnlyList<ItemPart> Model => Parts;
    private static readonly ItemPart[] Parts =
    [
        new(new(0.09f, 0.65f, 0.09f), new(0, 0.30f, 0), new(105, 72, 43)),
        new(new(0.12f, 0.10f, 0.12f), new(0, 0.59f, 0), new(124, 137, 143)),
        new(new(0.26f, 0.27f, 0.08f), new(0, 0.76f, 0), new(174, 187, 193)),
        new(new(0.18f, 0.08f, 0.07f), new(0, 0.93f, 0), new(210, 220, 222)),
        new(new(0.035f, 0.21f, 0.085f), new(-0.09f, 0.76f, 0), new(210, 220, 222))
    ];
    public override void Use(GameScene scene) { }
}
