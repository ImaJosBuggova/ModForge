using ModForge.Server;

namespace BaseMod.Server;

public sealed class Sword : ModDurableItem
{
    public override string ItemId => "base:sword";
    public override int MaxDurability => 100;
}
