using ModForge.Server;

namespace BaseMod.Server;

public sealed class Sandstone : ModBlock
{
    public override string BlockType => "BaseMod.Client.SandstoneBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Stone;
}
