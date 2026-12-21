using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;
using BaseMod.Shared;

namespace BaseMod.Client;

public abstract class WaterBlockBase(GameObject parent) : TexturedBlock<WaterBlockBase>(parent), IAnimatedChunkBatchedBlock
{
    protected override Color FallbackColor => new(45, 105, 200);
    protected override string TextureName => "water_still";
    protected override bool AnimateTexture => true;
    public override bool IsSolid => false;
    public override bool IsTransparent => true;
    public override bool IsFluid => true;
    public override Color ChunkTint => WorldBiome.At((int)System.Math.Floor(Position.X), (int)System.Math.Floor(Position.Z)) switch
    {
        Biome.Forest => new Color(65, 139, 130),
        Biome.Desert => new Color(54, 152, 187),
        Biome.Mountains => new Color(64, 135, 192),
        _ => new Color(45, 114, 195)
    };
    public void UpdateChunkTexture(Microsoft.Xna.Framework.Graphics.Texture2D texture, GameTime time) => AdvanceTexture(texture, time);
}

[ChunkBatched] public sealed class WaterBlock(GameObject parent) : WaterBlockBase(parent);
public abstract class WaterFlowBlockBase(GameObject parent) : WaterBlockBase(parent)
{
    protected override string TextureName => "water_flow";
}
[ChunkBatched, HiddenBlockItem] public sealed class WaterFlow1Block(GameObject parent) : WaterFlowBlockBase(parent);
[ChunkBatched, HiddenBlockItem] public sealed class WaterFlow2Block(GameObject parent) : WaterFlowBlockBase(parent);
[ChunkBatched, HiddenBlockItem] public sealed class WaterFlow3Block(GameObject parent) : WaterFlowBlockBase(parent);
[ChunkBatched, HiddenBlockItem] public sealed class WaterFlow4Block(GameObject parent) : WaterFlowBlockBase(parent);
[ChunkBatched, HiddenBlockItem] public sealed class WaterFlow5Block(GameObject parent) : WaterFlowBlockBase(parent);
[ChunkBatched, HiddenBlockItem] public sealed class WaterFlow6Block(GameObject parent) : WaterFlowBlockBase(parent);
[ChunkBatched, HiddenBlockItem] public sealed class WaterFlow7Block(GameObject parent) : WaterFlowBlockBase(parent);
