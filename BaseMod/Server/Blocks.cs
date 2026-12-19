using ModForge.Server;

namespace BaseMod.Server;

public sealed class Grass : ModBlock
{
    public override string BlockType => "BaseMod.Client.GrassBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Loose;
}

public sealed class Dirt : ModBlock
{
    public override string BlockType => "BaseMod.Client.DirtBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Loose;
}

public sealed class Stone : ModBlock
{
    public override string BlockType => "BaseMod.Client.StoneBlock";
}

public sealed class Cobblestone : ModBlock
{
    public override string BlockType => "BaseMod.Client.CobblestoneBlock";
}

public sealed class Sand : ModBlock
{
    public override string BlockType => "BaseMod.Client.SandBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Loose;
}

public sealed class Gravel : ModBlock
{
    public override string BlockType => "BaseMod.Client.GravelBlock";
    public override BlockMiningCategory MiningCategory => BlockMiningCategory.Loose;
}

public sealed class Bricks : ModBlock
{
    public override string BlockType => "BaseMod.Client.BricksBlock";
}

public sealed class Granite : ModBlock
{
    public override string BlockType => "BaseMod.Client.GraniteBlock";
}

public sealed class Andesite : ModBlock
{
    public override string BlockType => "BaseMod.Client.AndesiteBlock";
}