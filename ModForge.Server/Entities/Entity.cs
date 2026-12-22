using System.Numerics;
using System.Reflection;

namespace ModForge.Server.Entities;

public abstract class Entity
{
    public abstract byte Kind { get; }
    public abstract string Name { get; }
    // Points relative to the entity's position that must be free of blocks when it spawns.
    public virtual IReadOnlyList<Vector3> CollisionPoints => [Vector3.Zero];

    public static Dictionary<byte, Entity> Discover(IEnumerable<Assembly> assemblies)
    {
        var result = new Dictionary<byte, Entity>();
        foreach (var assembly in assemblies.Distinct())
        {
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException exception) { types = exception.Types.OfType<Type>().ToArray(); }
            foreach (var type in types.Where(type => typeof(Entity).IsAssignableFrom(type) && !type.IsAbstract &&
                         !type.ContainsGenericParameters && type.GetConstructor(Type.EmptyTypes) != null))
            {
                try
                {
                    var entity = (Entity)Activator.CreateInstance(type)!;
                    if (!result.TryAdd(entity.Kind, entity))
                        Console.WriteLine($"Entity kind {entity.Kind} is already registered; skipping {type.FullName}.");
                }
                catch (Exception exception) { Console.WriteLine($"Failed to register entity {type.FullName}: {exception.Message}"); }
            }
        }
        return result;
    }
}
