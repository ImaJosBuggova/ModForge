using ModForge.Server;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

var registry = BlockRegistry.Create([typeof(BaseMod.Server.Dirt).Assembly]);
foreach (string name in new[] { "Grass", "Dirt", "Sand", "Gravel" })
    Check(registry.TryGetBlock($"BaseMod.Client.{name}Block", out var block) &&
        block.MiningCategory == BlockMiningCategory.Loose, $"{name} must be loose");
foreach (string name in new[] { "Stone", "Cobblestone", "Bricks", "Granite", "Andesite" })
    Check(registry.TryGetBlock($"BaseMod.Client.{name}Block", out var block) &&
        block.MiningCategory == BlockMiningCategory.Default, $"{name} must not be loose");
Check(registry.TryGetBlock("ModForge.Client.Blocks.BasicBlock", out var basic) &&
    basic.MiningCategory == BlockMiningCategory.Default, "Basic block must default to non-loose");
Check(registry.TryGetMiningTool("base:shovel", out var tool) &&
    tool.MiningCategory == BlockMiningCategory.Loose && tool.MiningDamage > 1, "Shovel server registration");
ModForge.Client.ModLoader.LoadMods(Path.GetDirectoryName(typeof(BaseMod.Client.Shovel).Assembly.Location)!);
Check(ModForge.Client.ModLoader.TryGetItem("base:shovel", out var shovel) &&
    shovel is BaseMod.Client.Shovel && shovel.Model.Count > 1, "Shovel client registration and appearance");
Console.WriteLine("Shovel probe passed");
