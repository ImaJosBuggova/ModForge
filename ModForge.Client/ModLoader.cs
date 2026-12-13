using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Items;
using ModForge.Client.Rendering;
using ModForge.Core.Network;

namespace ModForge.Client;

public static class ModLoader
{
    public static List<Assembly> Mods { get; private set; } = [];

    public static void LoadMods(string modsDirectory)
    {
        Mods.Clear();

        foreach (var directory in new[] { Path.Combine(AppContext.BaseDirectory, "Mods"), Path.GetFullPath(modsDirectory) }.Distinct())
        {
            if (!Directory.Exists(directory)) continue;
            foreach (var modDirectory in new[] { directory }.Concat(Directory.GetDirectories(directory).OrderBy(path => path, StringComparer.Ordinal)))
            foreach (var modFile in Directory.GetFiles(modDirectory, "*.dll").OrderBy(path => path, StringComparer.Ordinal))
            {
                try
                {
                    var assembly = Assembly.LoadFrom(Path.GetFullPath(modFile));
                    if (!Mods.Contains(assembly)) Mods.Add(assembly);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Failed to load mod from {modFile}: {ex.Message}");
                }
            }
        }
    }

    public static Type FallbackBlockType => Mods.Select(assembly => assembly.GetType("ModForge.Client.Mods.Base.StoneBlock", false))
        .FirstOrDefault(type => type != null && typeof(Blocks.Block).IsAssignableFrom(type) &&
                                !type.IsAbstract && type.GetConstructor([typeof(GameObject)]) != null)
        ?? typeof(Blocks.BasicBlock);

    public static Type ResolveBlockType(string name)
    {
        var type = Type.GetType(name, false) ?? Mods.Select(assembly => assembly.GetType(name, false)).FirstOrDefault(candidate => candidate != null);
        if (type != null && typeof(Blocks.Block).IsAssignableFrom(type) && !type.IsAbstract &&
            type.GetConstructor([typeof(GameObject)]) != null)
            return type;

        Console.WriteLine($"Unknown or invalid block type '{name}'; using fallback block.");
        return FallbackBlockType;
    }

    public static ItemRegistry CreateItemRegistry()
    {
        var registry = new ItemRegistry();
        var types = GetModTypes();
        foreach (var type in types.Where(type => IsConstructible(type, typeof(IItemProvider), Type.EmptyTypes)))
        {
            try { ((IItemProvider)Activator.CreateInstance(type)).RegisterItems(registry); }
            catch (Exception exception)
            {
                Console.WriteLine($"Failed to register items from {type.FullName}: {exception.Message}");
            }
        }
        var registeredTypes = registry.Items.Select(item => item.GetType()).ToHashSet();
        foreach (var type in types.Where(type => IsConstructible(type, typeof(ItemDefinition), Type.EmptyTypes)))
        {
            if (registeredTypes.Contains(type)) continue;
            try { registry.Register((ItemDefinition)Activator.CreateInstance(type)); }
            catch (Exception exception)
            {
                Console.WriteLine($"Failed to register item {type.FullName}: {exception.Message}");
            }
        }
        BlockItems.Register(registry);
        return registry;
    }

    public static void RegisterWeatherEffects(WeatherRenderer renderer)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        var types = GetModTypes();
        foreach (var type in types.Where(type => IsConstructible(type, typeof(IWeatherProvider), Type.EmptyTypes)))
        {
            try { ((IWeatherProvider)Activator.CreateInstance(type)).RegisterWeather(renderer); }
            catch (Exception exception)
            {
                Console.WriteLine($"Failed to register weather from {type.FullName}: {exception.Message}");
            }
        }
        foreach (var type in types.Where(type => typeof(IWeatherEffect).IsAssignableFrom(type) &&
                     !type.IsAbstract && !type.IsInterface && !type.ContainsGenericParameters))
        {
            IWeatherEffect effect = null;
            try
            {
                var attribute = type.GetCustomAttribute<WeatherEffectAttribute>();
                if (attribute == null || renderer.HasEffectType(type)) continue;
                if (!WeatherData.IsValidType(attribute.Id)) throw new ArgumentException("Invalid weather type.");
                if (renderer.HasEffect(attribute.Id))
                {
                    Console.WriteLine($"Weather effect ID '{attribute.Id}' is already registered; skipping {type.FullName}.");
                    continue;
                }
                var constructor = type.GetConstructor([typeof(GraphicsDevice)]) ?? type.GetConstructor(Type.EmptyTypes);
                if (constructor == null) continue;
                effect = (IWeatherEffect)constructor.Invoke(constructor.GetParameters().Length == 0 ? [] : [renderer.GraphicsDevice]);
                renderer.Register(attribute.Id, effect);
                effect = null;
            }
            catch (Exception exception)
            {
                Console.WriteLine($"Failed to register weather effect {type.FullName}: {exception.Message}");
            }
            finally
            {
                try { effect?.Dispose(); }
                catch (Exception exception) { Console.WriteLine($"Failed to dispose weather effect {type.FullName}: {exception.Message}"); }
            }
        }
    }

    private static bool IsConstructible(Type type, Type contract, Type[] parameters) =>
        contract.IsAssignableFrom(type) && !type.IsAbstract && !type.IsInterface &&
        !type.ContainsGenericParameters && type.GetConstructor(parameters) != null;

    private static Type[] GetModTypes()
    {
        var result = new List<Type>();
        foreach (var assembly in Mods.OrderBy(assembly => assembly.FullName, StringComparer.Ordinal))
        {
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException exception)
            {
                Console.WriteLine($"Failed to load some types from {assembly.FullName}: {exception.Message}");
                types = exception.Types.Where(type => type != null).ToArray();
            }
            catch (Exception exception)
            {
                Console.WriteLine($"Failed to load types from {assembly.FullName}: {exception.Message}");
                continue;
            }
            result.AddRange(types.OrderBy(type => type.FullName, StringComparer.Ordinal));
        }
        return result.ToArray();
    }
}