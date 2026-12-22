using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.Blocks;

namespace BaseMod.Client;

[ChunkBatched]
public sealed class GrassBlock(GameObject parent) : TexturedBlock<GrassBlock>(parent)
{
    protected override Color FallbackColor => new(86, 145, 65);
    protected override string TextureName => "grass";
    protected override string TextureNameForFace(int face) => face switch
    {
        4 => "grass_block_top",
        5 => "dirt",
        _ => "grass_block_side"
    };
    protected override Color TextureTint(string textureName) =>
        textureName == "grass_block_top" ? new(105, 154, 67) : Color.White;
}
