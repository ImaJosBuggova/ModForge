using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class DirtBlock(GameObject parent) : TexturedBlock<DirtBlock>(parent)
{
    protected override Color FallbackColor => new(126, 87, 57);
    protected override string TextureName => "dirt";
}
