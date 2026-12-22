using ModForge.Server;

namespace BaseMod.Server;

public sealed class Granite : ModBlock
{
    public override string BlockType => "BaseMod.Client.GraniteBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Stone;
}
