using ModForge.Server;

namespace BaseMod.Server;

public sealed class Shovel : ModMiningTool
{
    public override string ItemId => "base:shovel";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Loose;
    public override int MiningDamage => 4;
    public override int MaxDurability => 100;
}

public sealed class Sword : ModDurableItem
{
    public override string ItemId => "base:sword";
    public override int MaxDurability => 100;
}
