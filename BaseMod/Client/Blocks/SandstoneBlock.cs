using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class SandstoneBlock(GameObject parent) : TexturedBlock<SandstoneBlock>(parent)
{
    protected override Color FallbackColor => new(214, 200, 150);
    protected override string TextureName => "sandstone";
}
