using System.Reflection;
using ModForge.Core;

namespace ModForge.Server;

public static class ModLoader
{
    private static readonly List<Assembly> assemblies = [typeof(WorldGen).Assembly];
    public static IReadOnlyList<Assembly> LoadedAssemblies => assemblies.AsReadOnly();

    public static void LoadMods()
    {
        assemblies.Clear();
        assemblies.Add(typeof(WorldGen).Assembly);
        foreach (var directory in new[] { Path.Combine(AppContext.BaseDirectory, "Mods"), Path.GetFullPath("Mods") }.Distinct())
        {
            if (!Directory.Exists(directory)) continue;
            var disabled = ModActivation.ReadDisabled(directory);
            foreach (var modDirectory in new[] { directory }.Concat(Directory.GetDirectories(directory)))
            foreach (var file in Directory.GetFiles(modDirectory, "*.dll"))
            {
                if (disabled.Contains(ModActivation.IdForFile(directory, file))) continue;
                try
                {
                    var assembly = Assembly.LoadFrom(Path.GetFullPath(file));
                    if (!assemblies.Contains(assembly)) assemblies.Add(assembly);
                }
                catch (Exception exception)
                {
                    Console.Error.WriteLine($"Failed to load mod from {file}: {exception.Message}");
                }
            }
        }
    }

    private static IEnumerable<Type> LoadTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException exception)
        {
            Console.Error.WriteLine($"Failed to load some types from {assembly.Location}: {exception.Message}");
            return exception.Types.OfType<Type>();
        }
    }

    public static Type[] WorldGenerators() => assemblies.SelectMany(LoadTypes)
        .Where(type => type.IsClass && !type.IsAbstract && type.IsSubclassOf(typeof(WorldGen)) &&
                       type.GetConstructor(Type.EmptyTypes) != null)
        .ToArray();

    public static Type? ResolveWorldGenerator(string name)
    {
        string normalizedName = name switch
        {
            "ModForge.Server.World.BaseWorldGen" => "BaseMod.Server.BaseWorldGen",
            "ModForge.Server.World.FlatWorldGen" => "BaseMod.Server.FlatWorldGen",
            "ModForge.Server.World.SingleBlockGen" => "BaseMod.Server.SingleBlockGen",
            _ => name
        };
        return WorldGenerators().FirstOrDefault(type => type.FullName == normalizedName);
    }
}