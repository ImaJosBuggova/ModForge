using ModForge.Server;
using ModForge.Core.Network;

namespace BaseMod.Server;

public abstract class Plant : ModBlock
{
    public override bool Solid => false;
    public override bool Opaque => false;
    public override bool Cutout => true;
    public override int MaxHealth => 1;
}

public sealed class ShortGrass : Plant
{
    public override string BlockType => "BaseMod.Client.ShortGrassBlock";
    public override IReadOnlyList<InventorySlot> GetDrops(Random random) => [new("base:seeds", 1)];
}
public sealed class Dandelion : Plant { public override string BlockType => "BaseMod.Client.DandelionBlock"; }
public sealed class Poppy : Plant { public override string BlockType => "BaseMod.Client.PoppyBlock"; }
public sealed class Cornflower : Plant { public override string BlockType => "BaseMod.Client.CornflowerBlock"; }
