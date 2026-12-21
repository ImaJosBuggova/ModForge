using ModForge.Server;

namespace BaseMod.Server;

public sealed class Planks : ModBlock
{
    public override string BlockType => "BaseMod.Client.PlanksBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Wood;
}
