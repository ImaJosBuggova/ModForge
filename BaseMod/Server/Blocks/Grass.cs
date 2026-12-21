using ModForge.Server;

namespace BaseMod.Server;

public sealed class Grass : ModBlock
{
    public override string BlockType => "BaseMod.Client.GrassBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Loose;
}
