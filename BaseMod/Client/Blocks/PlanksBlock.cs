using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class PlanksBlock(GameObject parent) : TexturedBlock<PlanksBlock>(parent)
{
    protected override Color FallbackColor => new(162, 130, 79);
    protected override string TextureName => "oak_planks";
}
