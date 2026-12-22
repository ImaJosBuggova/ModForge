using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class BricksBlock(GameObject parent) : TexturedBlock<BricksBlock>(parent)
{
    protected override Color FallbackColor => new(151, 70, 52);
    protected override string TextureName => "bricks";
}
