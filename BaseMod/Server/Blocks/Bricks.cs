using ModForge.Server;

namespace BaseMod.Server;

public sealed class Bricks : ModBlock
{
    public override string BlockType => "BaseMod.Client.BricksBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Stone;
}
