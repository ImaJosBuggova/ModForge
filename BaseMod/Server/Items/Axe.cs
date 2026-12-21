using ModForge.Server;

namespace BaseMod.Server;

public sealed class Axe : ModMiningTool
{
    public override string ItemId => "base:axe";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Wood;
    public override int MiningDamage => 4;
    public override int MaxDurability => 128;
}
