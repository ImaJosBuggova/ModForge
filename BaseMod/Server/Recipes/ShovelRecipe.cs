using ModForge.Core.Network;
using ModForge.Server;

namespace BaseMod.Server;

public sealed class ShovelRecipe : Recipe
{
    public override string Id => "base:shovel";
    public override string OutputItemId => "base:shovel";
    public override int DurationMs => 2000;
    public override RecipeIngredient[] Ingredients => [new("base:stick", 2), new("base:stone", 1)];
}
