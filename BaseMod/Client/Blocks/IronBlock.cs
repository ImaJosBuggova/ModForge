using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class IronBlock(GameObject parent) : TexturedBlock<IronBlock>(parent)
{
    protected override Color FallbackColor => new(210, 210, 210);
    protected override string TextureName => "iron_block";
}
