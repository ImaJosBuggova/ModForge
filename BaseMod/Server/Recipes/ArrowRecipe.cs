using ModForge.Core.Network;
using ModForge.Server;

namespace BaseMod.Server;

public sealed class ArrowRecipe : Recipe
{
    public override string Id => "base:arrow";
    public override string OutputItemId => "base:arrow";
    public override int OutputCount => 4;
    public override int DurationMs => 1500;
    public override RecipeIngredient[] Ingredients => [new("base:stick", 1), new("base:stone", 1)];
}
