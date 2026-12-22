using ModForge.Server;

namespace BaseMod.Server;

public sealed class Cobblestone : ModBlock
{
    public override string BlockType => "BaseMod.Client.CobblestoneBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Stone;
}
