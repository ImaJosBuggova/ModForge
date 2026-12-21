using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;
using ModForge.Core;

namespace ModForge.Client.Items;

public interface IBlockItem { }

public static class BlockItems
{
    public static bool IsBlock(Item item) => item is IBlockItem;

    public static IEnumerable<Item> Create()
    {
        foreach (var assembly in ModLoader.Mods.Prepend(typeof(Block).Assembly).Distinct())
        {
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (System.Reflection.ReflectionTypeLoadException exception)
            {
                types = exception.Types.Where(type => type != null).ToArray();
            }
            foreach (var type in types.Where(type => typeof(Block).IsAssignableFrom(type) && !type.IsAbstract &&
                         !type.ContainsGenericParameters && type.FullName != null &&
                         !type.IsDefined(typeof(HiddenBlockItemAttribute), false) &&
                         type.GetConstructor([typeof(GameObject)]) != null))
            {
                yield return new BlockItem(type);
            }
        }
    }

    private sealed class BlockItem(Type type) : Item, IBlockItem
    {
        public override Type BlockType => type;
        public override string Id => ItemIds.ForBlock(type.FullName);
        public override string Name => type.Name.EndsWith("Block", StringComparison.Ordinal) ? type.Name[..^5] : type.Name;
        public override string Icon => "#";
        public override Color Color => Color.White;
        public override void Use(GameScene scene) { }
    }
}