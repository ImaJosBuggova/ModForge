using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class GravelBlock(GameObject parent) : TexturedBlock<GravelBlock>(parent)
{
    protected override Color FallbackColor => new(133, 127, 124);
    protected override string TextureName => "gravel";
}
