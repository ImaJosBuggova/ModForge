using ModForge.Server;

namespace BaseMod.Server;

public abstract class WoodVariant : ModBlock
{
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Wood;
}

public abstract class LeafVariant : ModBlock
{
    public override bool Opaque => false;
    public override bool Cutout => true;
}

public sealed class BirchLog : WoodVariant { public override string BlockType => "BaseMod.Client.BirchLogBlock"; }
public sealed class SpruceLog : WoodVariant { public override string BlockType => "BaseMod.Client.SpruceLogBlock"; }
public sealed class BirchPlanks : WoodVariant { public override string BlockType => "BaseMod.Client.BirchPlanksBlock"; }
public sealed class SprucePlanks : WoodVariant { public override string BlockType => "BaseMod.Client.SprucePlanksBlock"; }
public sealed class BirchLeaves : LeafVariant { public override string BlockType => "BaseMod.Client.BirchLeavesBlock"; }
public sealed class SpruceLeaves : LeafVariant { public override string BlockType => "BaseMod.Client.SpruceLeavesBlock"; }
