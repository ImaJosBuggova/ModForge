using ModForge.Server;

namespace BaseMod.Server;

public sealed class Andesite : ModBlock
{
    public override string BlockType => "BaseMod.Client.AndesiteBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Stone;
}
