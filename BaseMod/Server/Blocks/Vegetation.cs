using ModForge.Server;

namespace BaseMod.Server;

public abstract class Plant : ModBlock
{
    public override bool Solid => false;
    public override bool Opaque => false;
    public override bool Cutout => true;
}

public sealed class ShortGrass : Plant { public override string BlockType => "BaseMod.Client.ShortGrassBlock"; }
public sealed class Dandelion : Plant { public override string BlockType => "BaseMod.Client.DandelionBlock"; }
public sealed class Poppy : Plant { public override string BlockType => "BaseMod.Client.PoppyBlock"; }
public sealed class Cornflower : Plant { public override string BlockType => "BaseMod.Client.CornflowerBlock"; }
