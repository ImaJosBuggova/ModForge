using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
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
        items = null;
        entityTypes = null;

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

    private static Dictionary<string, Item> items;

    public static IReadOnlyCollection<Item> Items => LoadItems().Values;

    public static bool TryGetItem(string id, out Item item) => LoadItems().TryGetValue(id, out item);

    private static Dictionary<string, Item> LoadItems()
    {
        if (items != null) return items;
        var result = new Dictionary<string, Item>(StringComparer.Ordinal);
        void Add(Item item)
        {
            if (string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Icon))
                throw new ArgumentException("Items require an ID, name and icon.");
            if (!result.TryAdd(item.Id, item)) throw new ArgumentException($"An item with ID '{item.Id}' is already registered.");
        }
        foreach (var type in GetModTypes().Where(type => IsConstructible(type, typeof(Item), Type.EmptyTypes)))
        {
            try { Add((Item)Activator.CreateInstance(type)); }
            catch (Exception exception) { Console.WriteLine($"Failed to register item {type.FullName}: {exception.Message}"); }
        }
        foreach (var item in BlockItems.Create())
        {
            try { Add(item); }
            catch (ArgumentException exception) { Console.WriteLine($"Failed to register block item {item.Id}: {exception.Message}"); }
        }
        return items = result;
    }

    private static Dictionary<byte, Type> entityTypes;

    public static Type ResolveEntityType(byte kind)
    {
        if (entityTypes == null)
        {
            var result = new Dictionary<byte, Type>();
            foreach (var type in GetModTypes().Where(type => IsConstructible(type, typeof(Entities.NetworkEntity), [typeof(Scenes.GameScene)])))
            {
                try
                {
                    var entity = (Entities.NetworkEntity)RuntimeHelpers.GetUninitializedObject(type);
                    if (!result.TryAdd(entity.Kind, type))
                        Console.WriteLine($"Entity kind {entity.Kind} is already registered; skipping {type.FullName}.");
                }
                catch (Exception exception) { Console.WriteLine($"Failed to register entity {type.FullName}: {exception.Message}"); }
            }
            entityTypes = result;
        }
        return entityTypes.GetValueOrDefault(kind);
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