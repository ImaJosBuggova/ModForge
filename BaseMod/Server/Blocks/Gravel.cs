using ModForge.Server;

namespace BaseMod.Server;

public sealed class Gravel : ModBlock
{
    public override string BlockType => "BaseMod.Client.GravelBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Loose;
}
