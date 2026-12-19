using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class CobblestoneBlock(GameObject parent) : TexturedBlock<CobblestoneBlock>(parent)
{
    protected override Color FallbackColor => new(110, 106, 102);
    protected override string TextureName => "cobblestone";
}
