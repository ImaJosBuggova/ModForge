using System.Reflection;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Server;

public abstract class Recipe
{
    public abstract string Id { get; }
    public abstract string OutputItemId { get; }
    public virtual int OutputCount => 1;
    public abstract int DurationMs { get; }
    public abstract RecipeIngredient[] Ingredients { get; }
}

public sealed class CraftingService
{
    private readonly Dictionary<string, RecipeDefinition> recipes = new(StringComparer.Ordinal);
    private readonly HashSet<NetworkPlayer> pending = [];
    private readonly InventoryService inventory;
    private readonly byte[] catalog;

    public CraftingService(InventoryService inventory, BlockRegistry registry, IEnumerable<Assembly> assemblies)
    {
        this.inventory = inventory;
        foreach (var assembly in assemblies.Distinct())
        {
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException exception)
            {
                Console.Error.WriteLine($"Failed to load some recipe types from {assembly.FullName}: {exception.Message}");
                types = exception.Types.OfType<Type>().ToArray();
            }
            foreach (var type in types.Where(type => typeof(Recipe).IsAssignableFrom(type) && type.IsClass &&
                         !type.IsAbstract && !type.ContainsGenericParameters && type.GetConstructor(Type.EmptyTypes) != null)
                         .OrderBy(type => type.FullName, StringComparer.Ordinal))
            {
                try
                {
                    var recipe = (Recipe)Activator.CreateInstance(type)!;
                    bool single = registry.TryGetDurableItem(recipe.OutputItemId, out _) ||
                        registry.TryGetEquipmentKind(recipe.OutputItemId, out _);
                    var definition = new RecipeDefinition(recipe.Id, recipe.OutputItemId, recipe.OutputCount,
                        recipe.DurationMs, recipe.Ingredients, single ? 1 : InventoryProtocol.MaxStack);
                    if (!CraftingProtocol.IsValid(definition) || !recipes.TryAdd(definition.Id, definition))
                        throw new ArgumentException("Invalid or duplicate recipe.");
                }
                catch (Exception exception) { Console.Error.WriteLine($"Failed to register recipe {type.FullName}: {exception.Message}"); }
            }
        }
        catalog = CraftingProtocol.Serialize(recipes.Values.OrderBy(recipe => recipe.Id, StringComparer.Ordinal).ToArray());
    }

    public void SendCatalog(NetworkPlayer player) => Send(player, CraftingProtocol.CatalogCode, catalog);

    public bool HandlePacket(NetworkPlayer player, NetworkPacket packet)
    {
        if (packet.Code != CraftingProtocol.RequestCode) return false;
        lock (Server.SyncRoot)
        {
            if (player.Player == null || !player.Connected || !player.HasTransform || player.AwaitingCorrection ||
                player.Stats.Get<int>("Health").Value <= 0 ||
                !CraftingProtocol.TryDeserialize<string>(packet.Data, out var id) ||
                !recipes.TryGetValue(id!, out var recipe))
            {
                Status(player, "Crafting request rejected.", 0);
                return true;
            }
            if (pending.Contains(player)) Status(player, "Already crafting.", 1);
            else if (!inventory.CanCraft(player, recipe)) Status(player, "Missing ingredients or inventory space.", 0);
            else
            {
                pending.Add(player);
                Status(player, $"Crafting {recipe.OutputItemId}...", recipe.DurationMs);
                _ = CompleteAsync(player, recipe);
            }
        }
        return true;
    }

    private async Task CompleteAsync(NetworkPlayer player, RecipeDefinition recipe)
    {
        await Task.Delay(recipe.DurationMs);
        lock (Server.SyncRoot)
        {
            try
            {
                if (!player.Connected || !Server.Players.ContainsKey(player) || player.Player == null) return;
                if (player.Stats.Get<int>("Health").Value <= 0)
                {
                    Status(player, "Crafting cancelled: player is dead.", 0);
                    return;
                }
                bool crafted = inventory.TryCraft(player, recipe);
                Status(player, crafted ? "Crafting complete." : "Crafting failed: ingredients or space changed.", 0);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"Crafting failed for player {player.Id}: {exception}");
                Status(player, "Crafting failed due to a server error.", 0);
            }
            finally { pending.Remove(player); }
        }
    }

    private static void Status(NetworkPlayer player, string message, int durationMs) =>
        Send(player, CraftingProtocol.StatusCode, CraftingProtocol.Serialize(new CraftingStatus(message, durationMs)));

    private static void Send(NetworkPlayer player, byte code, byte[] data)
    {
        try { player.Stream.SendPacket(new NetworkPacket(code, data)); }
        catch (IOException exception) { Console.Error.WriteLine($"Could not send crafting packet: {exception.Message}"); }
        catch (ObjectDisposedException exception) { Console.Error.WriteLine($"Could not send crafting packet: {exception.Message}"); }
    }
}
