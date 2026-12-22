using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class BirchLogBlock(GameObject parent) : TexturedBlock<BirchLogBlock>(parent)
{
    protected override Color FallbackColor => new(205, 200, 180);
    protected override string TextureName => "birch_log";
    protected override string TextureNameForFace(int face) => face is 4 or 5 ? "birch_log_top" : TextureName;
}

[ChunkBatched]
public sealed class SpruceLogBlock(GameObject parent) : TexturedBlock<SpruceLogBlock>(parent)
{
    protected override Color FallbackColor => new(75, 58, 38);
    protected override string TextureName => "spruce_log";
    protected override string TextureNameForFace(int face) => face is 4 or 5 ? "spruce_log_top" : TextureName;
}

[ChunkBatched]
public sealed class BirchLeavesBlock(GameObject parent) : TexturedBlock<BirchLeavesBlock>(parent)
{
    protected override Color FallbackColor => new(105, 150, 65);
    protected override string TextureName => "birch_leaves";
    protected override Color TextureTint(string textureName) => new(128, 167, 85);
    public override bool IsTransparent => true;
    public override bool IsCutout => true;
}

[ChunkBatched]
public sealed class SpruceLeavesBlock(GameObject parent) : TexturedBlock<SpruceLeavesBlock>(parent)
{
    protected override Color FallbackColor => new(55, 100, 65);
    protected override string TextureName => "spruce_leaves";
    protected override Color TextureTint(string textureName) => new(97, 140, 96);
    public override bool IsTransparent => true;
    public override bool IsCutout => true;
}

[ChunkBatched]
public sealed class BirchPlanksBlock(GameObject parent) : TexturedBlock<BirchPlanksBlock>(parent)
{
    protected override Color FallbackColor => new(198, 185, 140);
    protected override string TextureName => "birch_planks";
}

[ChunkBatched]
public sealed class SprucePlanksBlock(GameObject parent) : TexturedBlock<SprucePlanksBlock>(parent)
{
    protected override Color FallbackColor => new(115, 84, 48);
    protected override string TextureName => "spruce_planks";
}
