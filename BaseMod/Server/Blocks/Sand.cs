using ModForge.Server;

namespace BaseMod.Server;

public sealed class Sand : ModBlock
{
    public override string BlockType => "BaseMod.Client.SandBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Loose;
}
