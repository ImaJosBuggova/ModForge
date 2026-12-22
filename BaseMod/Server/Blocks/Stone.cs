using ModForge.Server;

namespace BaseMod.Server;

public sealed class Stone : ModBlock
{
    public override string BlockType => "BaseMod.Client.StoneBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Stone;
}
