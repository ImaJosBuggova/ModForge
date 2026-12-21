using ModForge.Core.Network;
using ModForge.Server;

namespace BaseMod.Server;

public sealed class SwordRecipe : Recipe
{
    public override string Id => "base:sword";
    public override string OutputItemId => "base:sword";
    public override int DurationMs => 2500;
    public override RecipeIngredient[] Ingredients => [new("base:stick", 1), new("base:stone", 2)];
}
