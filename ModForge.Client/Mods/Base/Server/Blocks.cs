using ModForge.Server;

namespace ModForge.Server.Mods.Base;

public sealed class Grass : ModBlock
{
    public override string BlockType => "ModForge.Client.Mods.Base.GrassBlock";
}

public sealed class Dirt : ModBlock
{
    public override string BlockType => "ModForge.Client.Mods.Base.DirtBlock";
}

public sealed class Stone : ModBlock
{
    public override string BlockType => "ModForge.Client.Mods.Base.StoneBlock";
}