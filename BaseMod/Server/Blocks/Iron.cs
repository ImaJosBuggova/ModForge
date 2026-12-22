using ModForge.Server;

namespace BaseMod.Server;

public sealed class Iron : ModBlock
{
    public override string BlockType => "BaseMod.Client.IronBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Stone;
}
