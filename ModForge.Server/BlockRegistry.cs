using System.Reflection;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Server;

public enum BlockMiningCategory { Default, Loose, Wood }

public sealed record BlockDefinition(string ItemId, string BlockType, int MaxHealth = 20, bool Opaque = true,
    BlockMiningCategory MiningCategory = BlockMiningCategory.Default);

public abstract class ModBlock
{
    public abstract string BlockType { get; }
    public virtual string ItemId => ItemIds.ForBlock(BlockType);
    public virtual int MaxHealth => 20;
    public virtual bool Opaque => true;
    public virtual BlockMiningCategory MiningCategory => BlockMiningCategory.Default;
}

public abstract class ModDurableItem
{
    public abstract string ItemId { get; }
    public virtual int MaxDurability => 0;
}

public abstract class ModMiningTool : ModDurableItem
{
    public abstract BlockMiningCategory MiningCategory { get; }
    public abstract int MiningDamage { get; }
}

public abstract class ModEquipmentItem
{
    public abstract string ItemId { get; }
    public abstract EquipmentKind EquipmentKind { get; }
}

public interface IBlockProvider
{
    void RegisterBlocks(BlockRegistry registry);
}

public sealed class BlockRegistry
{
    private const string LegacyBaseBlockPrefix = "ModForge.Client.Mods.Base.";
    private const string BaseBlockPrefix = "BaseMod.Client.";
    private readonly Dictionary<string, BlockDefinition> items = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ModMiningTool> miningTools = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ModDurableItem> durableItems = new(StringComparer.Ordinal);
    private readonly Dictionary<string, EquipmentKind> equipmentItems = new(StringComparer.Ordinal);

    public void Register(BlockDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (!InventoryProtocol.IsValidItem(new(definition.ItemId, 1)) ||
            !BlockInteractionProtocol.IsValidBlockType(definition.BlockType) || definition.MaxHealth <= 0 ||
            !Enum.IsDefined(definition.MiningCategory))
            throw new ArgumentException("Invalid block definition.", nameof(definition));
        if (!items.TryAdd(definition.ItemId, definition))
            throw new ArgumentException("Duplicate block item ID.", nameof(definition));
    }

    public bool TryGet(string itemId, out BlockDefinition definition) => items.TryGetValue(itemId, out definition!);

    public void RegisterMiningTool(ModMiningTool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);
        if (!InventoryProtocol.IsValidItem(new(tool.ItemId, 1)) || !Enum.IsDefined(tool.MiningCategory) ||
            tool.MiningDamage <= 1 || tool.MaxDurability < 0)
            throw new ArgumentException("Invalid mining tool.", nameof(tool));
        if (miningTools.ContainsKey(tool.ItemId) || (tool.MaxDurability > 0 && durableItems.ContainsKey(tool.ItemId)))
            throw new ArgumentException("Duplicate mining tool item ID.", nameof(tool));
        miningTools.Add(tool.ItemId, tool);
        if (tool.MaxDurability > 0) durableItems.Add(tool.ItemId, tool);
    }

    public bool TryGetMiningTool(string itemId, out ModMiningTool tool) => miningTools.TryGetValue(itemId, out tool!);
    public bool TryGetDurableItem(string itemId, out ModDurableItem item) => durableItems.TryGetValue(itemId, out item!);

    public void RegisterEquipmentItem(ModEquipmentItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!InventoryProtocol.IsValidItem(new(item.ItemId, 1)) || !Enum.IsDefined(item.EquipmentKind) ||
            !equipmentItems.TryAdd(item.ItemId, item.EquipmentKind))
            throw new ArgumentException("Invalid or duplicate equipment item.", nameof(item));
    }

    public bool TryGetEquipmentKind(string itemId, out EquipmentKind kind) => equipmentItems.TryGetValue(itemId, out kind);

    public void RegisterDurableItem(ModDurableItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!InventoryProtocol.IsValidItem(new(item.ItemId, 1)) || item.MaxDurability <= 0 ||
            !durableItems.TryAdd(item.ItemId, item))
            throw new ArgumentException("Invalid or duplicate durable item.", nameof(item));
    }

    public bool TryGetBlock(string blockType, out BlockDefinition definition)
    {
        string normalizedType = NormalizeLegacyBlockType(blockType);
        definition = items.Values.FirstOrDefault(value => NormalizeLegacyBlockType(value.BlockType) == normalizedType)!;
        return definition != null;
    }

    private static string NormalizeLegacyBlockType(string blockType) =>
        blockType.StartsWith(LegacyBaseBlockPrefix, StringComparison.Ordinal)
            ? BaseBlockPrefix + blockType[LegacyBaseBlockPrefix.Length..]
            : blockType;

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
                        registry.Register(new(block.ItemId, block.BlockType, block.MaxHealth, block.Opaque, block.MiningCategory));
                    }
                    if (typeof(ModEquipmentItem).IsAssignableFrom(type))
                        registry.RegisterEquipmentItem((ModEquipmentItem)Activator.CreateInstance(type)!);
                    if (typeof(ModMiningTool).IsAssignableFrom(type))
                        registry.RegisterMiningTool((ModMiningTool)Activator.CreateInstance(type)!);
                    else if (typeof(ModDurableItem).IsAssignableFrom(type))
                        registry.RegisterDurableItem((ModDurableItem)Activator.CreateInstance(type)!);
                }
                catch (Exception exception) { Console.WriteLine($"Failed to register block {type.FullName}: {exception.Message}"); }
            }
        }
        return registry;
    }
}