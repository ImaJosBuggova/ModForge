using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Scenes;

namespace BaseMod.Client;

public sealed class Axe : Item
{
    public override string Id => "base:axe";
    public override string Name => "Axe";
    public override string Icon => "Ax";
    public override Color Color => new(105, 117, 128);
    public override int MaxDurability => 128;
    public override IReadOnlyList<ItemPart> Model =>
    [
        new(new(0.09f, 0.7f, 0.09f), new(0, 0.32f, 0), new(99, 69, 45)),
        new(new(0.36f, 0.27f, 0.09f), new(0.12f, 0.7f, 0), new(198, 208, 211))
    ];
    public override void Use(GameScene scene) { }
}
