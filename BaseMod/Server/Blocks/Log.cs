using ModForge.Server;

namespace BaseMod.Server;

public sealed class Log : ModBlock
{
    public override string BlockType => "BaseMod.Client.LogBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Wood;
}
