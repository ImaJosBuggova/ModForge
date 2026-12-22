using ModForge.Server;

namespace BaseMod.Server;

public sealed class Snow : ModBlock
{
    public override string BlockType => "BaseMod.Client.SnowBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Loose;
}
