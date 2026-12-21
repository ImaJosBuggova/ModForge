using System.Text.Json;

namespace ModForge.Core.Network;

public sealed record RecipeIngredient(string ItemId, int Count);
public sealed record RecipeDefinition(string Id, string OutputItemId, int OutputCount, int DurationMs,
    RecipeIngredient[] Ingredients, int OutputStackLimit = InventoryProtocol.MaxStack);
public sealed record CraftingStatus(string Message, int DurationMs);

public static class CraftingProtocol
{
    public const byte CatalogCode = 23;
    public const byte RequestCode = 23;
    public const byte StatusCode = 24;
    public const int MaxDurationMs = 600_000;

    public static bool IsValid(RecipeDefinition? recipe) =>
        recipe != null && InventoryProtocol.IsValidItem(new(recipe.Id, 1)) &&
        InventoryProtocol.IsValidItem(new(recipe.OutputItemId, recipe.OutputCount)) &&
        (recipe.OutputStackLimit == 1 || recipe.OutputStackLimit == InventoryProtocol.MaxStack) &&
        recipe.DurationMs > 0 && recipe.DurationMs <= MaxDurationMs &&
        recipe.Ingredients is { Length: > 0 and <= 32 } &&
        recipe.Ingredients.All(ingredient => ingredient != null &&
            InventoryProtocol.IsValidItem(new(ingredient.ItemId, ingredient.Count))) &&
        recipe.Ingredients.Select(ingredient => ingredient.ItemId).Distinct(StringComparer.Ordinal).Count() ==
            recipe.Ingredients.Length;

    public static bool HasIngredients(RecipeDefinition recipe, InventorySlot?[] slots)
    {
        return recipe.Ingredients.All(ingredient =>
            slots.Take(InventoryProtocol.StorageSlotCount)
                .Where(slot => slot?.ItemId == ingredient.ItemId && slot.Durability == null)
                .Sum(slot => (long)slot!.Count) >= ingredient.Count);
    }

    public static bool HasOutputSpace(RecipeDefinition recipe, InventorySlot?[] slots)
    {
        var storage = slots.Take(InventoryProtocol.StorageSlotCount).ToArray();
        foreach (var ingredient in recipe.Ingredients)
        {
            int remaining = ingredient.Count;
            for (int index = 0; index < storage.Length && remaining > 0; index++)
            {
                if (storage[index] is not { Durability: null } slot || slot.ItemId != ingredient.ItemId) continue;
                int used = Math.Min(remaining, slot.Count);
                storage[index] = slot.Count == used ? null : slot with { Count = slot.Count - used };
                remaining -= used;
            }
            if (remaining > 0) return false;
        }
        long capacity = 0;
        foreach (var slot in storage)
        {
            if (slot == null) capacity += recipe.OutputStackLimit;
            else if (recipe.OutputStackLimit > 1 && slot.Durability == null && slot.ItemId == recipe.OutputItemId)
                capacity += Math.Max(0, recipe.OutputStackLimit - slot.Count);
        }
        return capacity >= recipe.OutputCount;
    }

    public static byte[] Serialize<T>(T value)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(value);
        if (bytes.Length > ushort.MaxValue) throw new ArgumentException("Crafting packet is too large.");
        return bytes;
    }

    public static bool TryDeserialize<T>(byte[] data, out T? value)
    {
        value = default;
        if (data.Length == 0 || data.Length > ushort.MaxValue) return false;
        try { value = JsonSerializer.Deserialize<T>(data); return value != null; }
        catch (JsonException) { return false; }
        catch (NotSupportedException) { return false; }
    }
}
