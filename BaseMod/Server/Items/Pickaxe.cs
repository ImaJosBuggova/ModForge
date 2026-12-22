using ModForge.Server;

namespace BaseMod.Server;

public sealed class Pickaxe : ModMiningTool
{
    public override string ItemId => "base:pickaxe";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Stone;
    public override int MiningDamage => 4;
    public override int MaxDurability => 128;
}
