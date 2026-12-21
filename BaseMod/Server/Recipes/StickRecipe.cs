using ModForge.Core.Network;
using ModForge.Server;

namespace BaseMod.Server;

public sealed class StickRecipe : Recipe
{
    public override string Id => "base:stick";
    public override string OutputItemId => "base:stick";
    public override int OutputCount => 4;
    public override int DurationMs => 1000;
    public override RecipeIngredient[] Ingredients => [new("base:planks", 2)];
}
