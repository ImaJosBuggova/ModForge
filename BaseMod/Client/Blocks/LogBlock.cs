using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class LogBlock(GameObject parent) : TexturedBlock<LogBlock>(parent)
{
    protected override Color FallbackColor => new(112, 89, 55);
    protected override string TextureName => "oak_log";
    protected override string TextureNameForFace(int face) =>
        face is 4 or 5 ? "oak_log_top" : "oak_log";
}
