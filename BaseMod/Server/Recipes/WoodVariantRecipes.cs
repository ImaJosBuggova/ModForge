using ModForge.Core.Network;
using ModForge.Server;

namespace BaseMod.Server;

public sealed class BirchPlanksRecipe : Recipe
{
    public override string Id => "base:birchplanks";
    public override string OutputItemId => "base:birchplanks";
    public override int OutputCount => 4;
    public override int DurationMs => 1000;
    public override RecipeIngredient[] Ingredients => [new("base:birchlog", 1)];
}

public sealed class SprucePlanksRecipe : Recipe
{
    public override string Id => "base:spruceplanks";
    public override string OutputItemId => "base:spruceplanks";
    public override int OutputCount => 4;
    public override int DurationMs => 1000;
    public override RecipeIngredient[] Ingredients => [new("base:sprucelog", 1)];
}

public sealed class BirchStickRecipe : Recipe
{
    public override string Id => "base:birchsticks";
    public override string OutputItemId => "base:stick";
    public override int OutputCount => 4;
    public override int DurationMs => 1000;
    public override RecipeIngredient[] Ingredients => [new("base:birchplanks", 2)];
}

public sealed class SpruceStickRecipe : Recipe
{
    public override string Id => "base:sprucesticks";
    public override string OutputItemId => "base:stick";
    public override int OutputCount => 4;
    public override int DurationMs => 1000;
    public override RecipeIngredient[] Ingredients => [new("base:spruceplanks", 2)];
}
