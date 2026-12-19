using System.Reflection;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Server;

public sealed record BlockDefinition(string ItemId, string BlockType, int MaxHealth = 20, bool Opaque = true);

public abstract class ModBlock
{
    public abstract string BlockType { get; }
    public virtual string ItemId => ItemIds.ForBlock(BlockType);
    public virtual int MaxHealth => 20;
    public virtual bool Opaque => true;
}

public interface IBlockProvider
{
    void RegisterBlocks(BlockRegistry registry);
}

public sealed class BlockRegistry
{
    private readonly Dictionary<string, BlockDefinition> items = new(StringComparer.Ordinal);

    public void Register(BlockDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (!InventoryProtocol.IsValidItem(new(definition.ItemId, 1)) ||
            !BlockInteractionProtocol.IsValidBlockType(definition.BlockType) || definition.MaxHealth <= 0)
            throw new ArgumentException("Invalid block definition.", nameof(definition));
        if (!items.TryAdd(definition.ItemId, definition))
            throw new ArgumentException("Duplicate block item ID.", nameof(definition));
    }

    public bool TryGet(string itemId, out BlockDefinition definition) => items.TryGetValue(itemId, out definition!);

    public bool TryGetBlock(string blockType, out BlockDefinition definition)
    {
        definition = items.Values.FirstOrDefault(value => value.BlockType == blockType)!;
        return definition != null;
    }

    public static BlockRegistry Create(IEnumerable<Assembly> assemblies)
    {
        var registry = new BlockRegistry();
        registry.Register(new(ItemIds.ForBlock("ModForge.Client.Blocks.BasicBlock"), "ModForge.Client.Blocks.BasicBlock"));
        foreach (var assembly in assemblies.Distinct())
        {
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException exception) { types = exception.Types.OfType<Type>().ToArray(); }
            foreach (var type in types.Where(type => type.IsClass && !type.IsAbstract && !type.ContainsGenericParameters &&
                         type.GetConstructor(Type.EmptyTypes) != null))
            {
                try
                {
                    if (typeof(IBlockProvider).IsAssignableFrom(type))
                        ((IBlockProvider)Activator.CreateInstance(type)!).RegisterBlocks(registry);
                    if (typeof(ModBlock).IsAssignableFrom(type))
                    {
                        var block = (ModBlock)Activator.CreateInstance(type)!;
                        registry.Register(new(block.ItemId, block.BlockType, block.MaxHealth, block.Opaque));
                    }
                }
                catch (Exception exception) { Console.WriteLine($"Failed to register block {type.FullName}: {exception.Message}"); }
            }
        }
        return registry;
    }
}