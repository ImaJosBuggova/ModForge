using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class SnowBlock(GameObject parent) : TexturedBlock<SnowBlock>(parent)
{
    protected override Color FallbackColor => new(240, 246, 248);
    protected override string TextureName => "snow";
}
