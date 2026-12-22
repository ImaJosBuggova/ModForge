using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Items;
using ModForge.Client.Rendering;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Client;

public static class ModLoader
{
    private const string LegacyBaseBlockPrefix = "ModForge.Client.Mods.Base.";
    private const string BaseBlockPrefix = "BaseMod.Client.";

    public static List<Assembly> Mods { get; private set; } = [];
    public sealed class DiscoveredMod(string root, string id)
    {
        public string Root { get; } = root;
        public string Id { get; } = id;
        public string Name => Id;
        public bool Enabled { get; internal set; }
        public string Error { get; internal set; }
        internal List<Assembly> Assemblies { get; } = [];
        internal List<string> Files { get; } = [];
    }

    private static readonly List<DiscoveredMod> discoveredMods = [];
    public static IReadOnlyList<DiscoveredMod> DiscoveredMods => discoveredMods.AsReadOnly();

    private static void RefreshActiveMods()
    {
        Mods.Clear();
        Mods.AddRange(discoveredMods.Where(mod => mod.Enabled && mod.Error == null)
            .SelectMany(mod => mod.Assemblies).Distinct());
        items = null;
        entityTypes = null;
    }

    public static void SetEnabled(DiscoveredMod mod, bool enabled)
    {
        if (!discoveredMods.Contains(mod)) throw new ArgumentException("Mod was not discovered.", nameof(mod));
        if (enabled && mod.Error != null) throw new InvalidOperationException($"Mod '{mod.Name}' is unavailable: {mod.Error}");
        if (enabled && mod.Files.Any(file => !File.Exists(file)))
            throw new InvalidOperationException($"Mod '{mod.Name}' has missing files. Refresh by restarting the client.");
        ModActivation.SetEnabled(mod.Root, mod.Id, enabled);
        mod.Enabled = enabled;
        RefreshActiveMods();
    }

    public static void LoadMods(string modsDirectory)
    {
        discoveredMods.Clear();
        RefreshActiveMods();

        foreach (var directory in new[] { Path.Combine(AppContext.BaseDirectory, "Mods"), Path.GetFullPath(modsDirectory) }.Distinct())
        {
            if (!Directory.Exists(directory)) continue;
            var disabled = ModActivation.ReadDisabled(directory);
            foreach (var modDirectory in new[] { directory }.Concat(Directory.GetDirectories(directory).OrderBy(path => path, StringComparer.Ordinal)))
            foreach (var modFile in Directory.GetFiles(modDirectory, "*.dll").OrderBy(path => path, StringComparer.Ordinal))
            {
                string id = ModActivation.IdForFile(directory, modFile);
                var mod = discoveredMods.FirstOrDefault(entry => entry.Root == directory && entry.Id == id);
                if (mod == null)
                {
                    mod = new DiscoveredMod(directory, id) { Enabled = !disabled.Contains(id) };
                    discoveredMods.Add(mod);
                }
                mod.Files.Add(modFile);
                try
                {
                    var assembly = Assembly.LoadFrom(Path.GetFullPath(modFile));
                    if (!mod.Assemblies.Contains(assembly)) mod.Assemblies.Add(assembly);
                }
                catch (Exception ex)
                {
                    mod.Error = ex.Message;
                    Console.WriteLine($"Failed to load mod from {modFile}: {ex.Message}");
                }
            }
        }
        RefreshActiveMods();
    }

    public static Type FallbackBlockType => Mods.Select(assembly => assembly.GetType("BaseMod.Client.StoneBlock", false))
        .FirstOrDefault(type => type != null && typeof(Blocks.Block).IsAssignableFrom(type) &&
                                !type.IsAbstract && type.GetConstructor([typeof(GameObject)]) != null)
        ?? typeof(Blocks.BasicBlock);

    public static Type ResolveBlockType(string name)
    {
        string normalizedName = NormalizeLegacyBlockType(name);
        var type = Type.GetType(normalizedName, false);
        if (type != null && type.Assembly != typeof(Blocks.Block).Assembly && !Mods.Contains(type.Assembly)) type = null;
        int separator = normalizedName.IndexOf(',');
        string typeName = separator < 0 ? normalizedName : normalizedName[..separator].Trim();
        string assemblyName = separator < 0 ? null : normalizedName[(separator + 1)..].Split(',')[0].Trim();
        type ??= Mods.Where(assembly => assemblyName == null || assembly.GetName().Name == assemblyName)
            .Select(assembly => assembly.GetType(typeName, false)).FirstOrDefault(candidate => candidate != null);
        if (type != null && typeof(Blocks.Block).IsAssignableFrom(type) && !type.IsAbstract &&
            type.GetConstructor([typeof(GameObject)]) != null)
            return type;

        Console.WriteLine($"Unknown or invalid block type '{name}'; using fallback block.");
        return FallbackBlockType;
    }

    private static string NormalizeLegacyBlockType(string name)
    {
        int assemblySeparator = name.IndexOf(',');
        string typeName = assemblySeparator < 0 ? name : name[..assemblySeparator].TrimEnd();
        if (!typeName.StartsWith(LegacyBaseBlockPrefix, StringComparison.Ordinal)) return name;
        return BaseBlockPrefix + typeName[LegacyBaseBlockPrefix.Length..] +
               (assemblySeparator < 0 ? string.Empty : name[assemblySeparator..]);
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