using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class LeavesBlock(GameObject parent) : TexturedBlock<LeavesBlock>(parent)
{
    protected override Color FallbackColor => new(70, 120, 55);
    protected override string TextureName => "oak_leaves";
    protected override Color TextureTint(string textureName) => new(105, 154, 67);
    public override bool IsTransparent => true;
    public override bool IsCutout => true;
}
