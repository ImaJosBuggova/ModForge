using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class GraniteBlock(GameObject parent) : TexturedBlock<GraniteBlock>(parent)
{
    protected override Color FallbackColor => new(151, 94, 78);
    protected override string TextureName => "granite";
}
