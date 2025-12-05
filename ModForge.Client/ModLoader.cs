using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace ModForge.Client;

public static class ModLoader
{
    public static List<Assembly> Mods { get; private set; } = [];

    public static void LoadMods(string modsDirectory)
    {
        Mods.Clear();

        Directory.CreateDirectory(modsDirectory);

        foreach (var modFile in Directory.GetFiles(modsDirectory, "*.dll"))
        {
            try
            {
                Mods.Add(Assembly.LoadFrom(modFile));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to load mod from {modFile}: {ex.Message}");
            }
        }
    }
}