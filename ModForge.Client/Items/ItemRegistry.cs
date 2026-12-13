using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ModForge.Client.Scenes;

namespace ModForge.Client.Items;

public abstract class ItemDefinition
{
    public abstract string Id { get; }
    public abstract string Name { get; }
    public abstract string Icon { get; }
    public abstract Color Color { get; }
    public abstract void Use(GameScene scene);
}

public interface IItemProvider
{
    void RegisterItems(ItemRegistry registry);
}

public sealed class ItemRegistry
{
    private readonly Dictionary<string, ItemDefinition> items = new(StringComparer.Ordinal);
    private readonly List<ItemDefinition> orderedItems = new();

    public IReadOnlyList<ItemDefinition> Items => orderedItems.AsReadOnly();

    public void Register(ItemDefinition item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Name) ||
            string.IsNullOrWhiteSpace(item.Icon))
            throw new ArgumentException("Items require an ID, name and icon.", nameof(item));
        if (!items.TryAdd(item.Id, item))
            throw new ArgumentException($"An item with ID '{item.Id}' is already registered.", nameof(item));
        orderedItems.Add(item);
    }

    public bool TryGet(string id, out ItemDefinition item) => items.TryGetValue(id, out item);
}