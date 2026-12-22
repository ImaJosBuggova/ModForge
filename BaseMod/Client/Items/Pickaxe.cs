using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ModForge.Client.Blocks;
using ModForge.Client.Items;
using ModForge.Client.Scenes;

namespace BaseMod.Client;

public sealed class Pickaxe : Item
{
    public override string Id => "base:pickaxe";
    public override string Name => "Pickaxe";
    public override string Icon => "Pk";
    public override Color Color => new(105, 117, 128);
    public override int MaxDurability => 128;
    public override int PredictMiningDamage(Block block) =>
        block is StoneBlock or CobblestoneBlock or BricksBlock or GraniteBlock or AndesiteBlock or SandstoneBlock or IronBlock ? 4 : 1;
    public override IReadOnlyList<ItemPart> Model => Parts;
    private static readonly ItemPart[] Parts =
    [
        new(new(0.09f, 0.72f, 0.09f), new(0, 0.34f, 0), new(105, 72, 43)),
        new(new(0.58f, 0.13f, 0.12f), new(0, 0.70f, 0), new(149, 161, 168)),
        new(new(0.10f, 0.19f, 0.10f), new(-0.31f, 0.65f, 0), new(195, 205, 210), -0.3f),
        new(new(0.10f, 0.19f, 0.10f), new(0.31f, 0.65f, 0), new(195, 205, 210), 0.3f)
    ];
    public override void Use(GameScene scene) { }
}
