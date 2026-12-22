using ModForge.Server;
using ModForge.Core.Network;

namespace BaseMod.Server;

public sealed class Grass : ModBlock
{
    public override string BlockType => "BaseMod.Client.GrassBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Loose;
    public override IReadOnlyList<InventorySlot> GetDrops(Random random) => [new("base:dirt", 1)];
    public override string CoveredReplacementType => "BaseMod.Client.DirtBlock";
}
