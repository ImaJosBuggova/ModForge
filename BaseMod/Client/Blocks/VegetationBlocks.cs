using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

public abstract class PlantBlock<T> : TexturedBlock<T>, ICrossedPlantBlock
    where T : PlantBlock<T>
{
    protected PlantBlock(GameObject parent) : base(parent) => SetMaxHealth(1);
    protected override Color FallbackColor => Color.Green;
    public override bool IsSolid => false;
    public override bool IsTransparent => true;
    public override bool IsCutout => true;
}

[ChunkBatched]
public sealed class ShortGrassBlock(GameObject parent) : PlantBlock<ShortGrassBlock>(parent)
{
    protected override string TextureName => "short_grass";
    protected override Color TextureTint(string textureName) => new(105, 154, 67);
}

[ChunkBatched]
public sealed class DandelionBlock(GameObject parent) : PlantBlock<DandelionBlock>(parent)
{
    protected override string TextureName => "dandelion";
}

[ChunkBatched]
public sealed class PoppyBlock(GameObject parent) : PlantBlock<PoppyBlock>(parent)
{
    protected override string TextureName => "poppy";
}

[ChunkBatched]
public sealed class CornflowerBlock(GameObject parent) : PlantBlock<CornflowerBlock>(parent)
{
    protected override string TextureName => "cornflower";
}
