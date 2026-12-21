using ModForge.Server;

namespace BaseMod.Server;

public sealed class Leaves : ModBlock
{
    public override string BlockType => "BaseMod.Client.LeavesBlock";
    public override bool Opaque => false;
    public override bool Cutout => true;
}
