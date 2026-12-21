using ModForge.Core.Network;
using ModForge.Server;

namespace BaseMod.Server;

public sealed class BowRecipe : Recipe
{
    public override string Id => "base:bow";
    public override string OutputItemId => "base:bow";
    public override int DurationMs => 2500;
    public override RecipeIngredient[] Ingredients => [new("base:stick", 3)];
}
