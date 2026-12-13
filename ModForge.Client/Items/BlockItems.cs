using System;
using System.Linq;
using Microsoft.Xna.Framework;
using ModForge.Client.Blocks;
using ModForge.Client.Scenes;

namespace ModForge.Client.Items;

public interface IBlockItemDefinition { }

public static class BlockItems
{
    public static bool IsBlock(ItemDefinition item) => item is IBlockItemDefinition;

    public static void Register(ItemRegistry registry)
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
                         type.GetConstructor([typeof(GameObject)]) != null))
            {
                if (!registry.TryGet(type.FullName, out _)) registry.Register(new BlockItem(type));
            }
        }
    }

    private sealed class BlockItem(Type type) : ItemDefinition, IBlockItemDefinition
    {
        public override string Id => type.FullName;
        public override string Name => type.Name.EndsWith("Block", StringComparison.Ordinal) ? type.Name[..^5] : type.Name;
        public override string Icon => "#";
        public override Color Color => Color.White;
        public override void Use(GameScene scene) { }
    }
}