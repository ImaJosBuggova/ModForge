using ModForge.Server;

namespace BaseMod.Server;

public sealed class Water : ModBlock
{
    public override string BlockType => "BaseMod.Client.WaterBlock";
    public override bool Opaque => false;
    public override bool Solid => false;
    public override IReadOnlyList<string> FlowBlockTypes { get; } =
        Enumerable.Range(1, 7).Select(level => $"BaseMod.Client.WaterFlow{level}Block").ToArray();
}
