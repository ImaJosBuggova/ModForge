using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class SandBlock(GameObject parent) : TexturedBlock<SandBlock>(parent)
{
    protected override Color FallbackColor => new(219, 207, 151);
    protected override string TextureName => "sand";
}
