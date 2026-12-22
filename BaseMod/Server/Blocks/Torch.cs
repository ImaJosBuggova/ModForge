#nullable enable
using System.Numerics;
using ModForge.Server;

namespace BaseMod.Server;

public sealed class Torch : ModBlock
{
    public override string BlockType => "BaseMod.Client.TorchBlock";
    public override bool Solid => false;
    public override bool Opaque => false;
    public override bool Cutout => true;
    public override int MaxHealth => 1;
    public override IReadOnlyList<string?> PlacementTypes =>
    [
        "BaseMod.Client.TorchWestBlock", "BaseMod.Client.TorchEastBlock", null, BlockType,
        "BaseMod.Client.TorchNorthBlock", "BaseMod.Client.TorchSouthBlock"
    ];

    public override (Vector3 min, Vector3 max) GetBounds(string blockType)
    {
        var offset = blockType switch
        {
            "BaseMod.Client.TorchWestBlock" => new Vector3(0.32f, 0, 0),
            "BaseMod.Client.TorchEastBlock" => new Vector3(-0.32f, 0, 0),
            "BaseMod.Client.TorchNorthBlock" => new Vector3(0, 0, 0.32f),
            "BaseMod.Client.TorchSouthBlock" => new Vector3(0, 0, -0.32f),
            _ => Vector3.Zero
        };
        return (offset + new Vector3(-0.15f, -0.5f, -0.15f),
            offset + new Vector3(0.15f, 0.25f, 0.15f));
    }
}
