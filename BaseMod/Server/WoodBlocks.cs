using ModForge.Server;

namespace BaseMod.Server;

public sealed class Log : ModBlock
{
    public override string BlockType => "BaseMod.Client.LogBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Wood;
}

public sealed class Planks : ModBlock
{
    public override string BlockType => "BaseMod.Client.PlanksBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Wood;
}

public sealed class Leaves : ModBlock
{
    public override string BlockType => "BaseMod.Client.LeavesBlock";
}
