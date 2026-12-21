using ModForge.Core.Network;
using ModForge.Server;

namespace BaseMod.Server;

public sealed class PlanksRecipe : Recipe
{
    public override string Id => "base:planks";
    public override string OutputItemId => "base:planks";
    public override int OutputCount => 4;
    public override int DurationMs => 1000;
    public override RecipeIngredient[] Ingredients => [new("base:log", 1)];
}
