using ModForge.Core.Network;
using ModForge.Server;

namespace BaseMod.Server;

public sealed class AxeRecipe : Recipe
{
    public override string Id => "base:axe";
    public override string OutputItemId => "base:axe";
    public override int DurationMs => 2500;
    public override RecipeIngredient[] Ingredients => [new("base:stick", 2), new("base:stone", 3)];
}
