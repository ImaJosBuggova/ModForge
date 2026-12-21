using ModForge.Server;

namespace BaseMod.Server;

public sealed class Dirt : ModBlock
{
    public override string BlockType => "BaseMod.Client.DirtBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Loose;
}
