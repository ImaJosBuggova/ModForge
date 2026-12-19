using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class AndesiteBlock(GameObject parent) : TexturedBlock<AndesiteBlock>(parent)
{
    protected override Color FallbackColor => new(132, 130, 125);
    protected override string TextureName => "andesite";
}
