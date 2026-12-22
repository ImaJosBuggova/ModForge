using ModForge.Server;

namespace BaseMod.Server;

public sealed class Water : ModFluid
{
    public override string BlockType => "BaseMod.Client.WaterBlock";
    public override IReadOnlyList<string> FlowBlockTypes { get; } =
        Enumerable.Range(1, 7).Select(level => $"BaseMod.Client.WaterFlow{level}Block").ToArray();
}
