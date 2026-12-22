using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;
using BaseMod.Shared;

namespace BaseMod.Client;

public abstract class WaterBlockBase(GameObject parent) : TexturedBlock<WaterBlockBase>(parent), IAnimatedChunkBatchedBlock, IFluidBlock
{
    protected override Color FallbackColor => new(45, 105, 200);
    protected override string TextureName => "water_still";
    protected override bool AnimateTexture => true;
    public override bool IsSolid => false;
    public override bool IsTransparent => true;
    public override bool IsFluid => true;
    public string FluidId => "base:water";
    public virtual int FlowLevel => 0;
    public int MaxFlowLevel => 7;
    public System.Type FlowBlockType(int level) => level switch
    {
        1 => typeof(WaterFlow1Block), 2 => typeof(WaterFlow2Block), 3 => typeof(WaterFlow3Block),
        4 => typeof(WaterFlow4Block), 5 => typeof(WaterFlow5Block), 6 => typeof(WaterFlow6Block),
        7 => typeof(WaterFlow7Block), _ => throw new System.ArgumentOutOfRangeException(nameof(level))
    };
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
[ChunkBatched, HiddenBlockItem] public sealed class WaterFlow1Block(GameObject parent) : WaterFlowBlockBase(parent) { public override int FlowLevel => 1; }
[ChunkBatched, HiddenBlockItem] public sealed class WaterFlow2Block(GameObject parent) : WaterFlowBlockBase(parent) { public override int FlowLevel => 2; }
[ChunkBatched, HiddenBlockItem] public sealed class WaterFlow3Block(GameObject parent) : WaterFlowBlockBase(parent) { public override int FlowLevel => 3; }
[ChunkBatched, HiddenBlockItem] public sealed class WaterFlow4Block(GameObject parent) : WaterFlowBlockBase(parent) { public override int FlowLevel => 4; }
[ChunkBatched, HiddenBlockItem] public sealed class WaterFlow5Block(GameObject parent) : WaterFlowBlockBase(parent) { public override int FlowLevel => 5; }
[ChunkBatched, HiddenBlockItem] public sealed class WaterFlow6Block(GameObject parent) : WaterFlowBlockBase(parent) { public override int FlowLevel => 6; }
[ChunkBatched, HiddenBlockItem] public sealed class WaterFlow7Block(GameObject parent) : WaterFlowBlockBase(parent) { public override int FlowLevel => 7; }
