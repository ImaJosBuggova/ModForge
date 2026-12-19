using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class StoneBlock(GameObject parent) : TexturedBlock<StoneBlock>(parent)
{
    protected override Color FallbackColor => new(120, 124, 125);
    protected override string TextureName => "stone";
}
