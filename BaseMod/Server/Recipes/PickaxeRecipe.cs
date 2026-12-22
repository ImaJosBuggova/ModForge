using ModForge.Core.Network;
using ModForge.Server;

namespace BaseMod.Server;

public sealed class PickaxeRecipe : Recipe
{
    public override string Id => "base:pickaxe";
    public override string OutputItemId => "base:pickaxe";
    public override int DurationMs => 2500;
    public override RecipeIngredient[] Ingredients => [new("base:stick", 2), new("base:stone", 3)];
}
