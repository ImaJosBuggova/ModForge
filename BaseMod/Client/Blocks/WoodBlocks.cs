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

[ChunkBatched]
public sealed class PlanksBlock(GameObject parent) : TexturedBlock<PlanksBlock>(parent)
{
    protected override Color FallbackColor => new(162, 130, 79);
    protected override string TextureName => "oak_planks";
}

[ChunkBatched]
public sealed class LeavesBlock(GameObject parent) : TexturedBlock<LeavesBlock>(parent)
{
    protected override Color FallbackColor => new(70, 120, 55);
    protected override string TextureName => "oak_leaves";
    protected override Color TextureTint(string textureName) => new(105, 154, 67);
}
