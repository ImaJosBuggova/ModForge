using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace ModForge.Server
{
    public static class Startup
    {
        public static DirectoryInfo SelectOrCreateSave()
        {
            var savesDir = Directory.CreateDirectory("Saves");
            var saves = savesDir.GetDirectories();

            Console.WriteLine("Select save:");
            Console.WriteLine("[N] Create new save");

            for (int i = 0; i < saves.Length; i++)
                Console.WriteLine($"[{i}] {saves[i].Name}");

            var line = Console.ReadLine() 
                ?? throw new Exception("Value must be selected");

            if (line.Equals("N", StringComparison.OrdinalIgnoreCase))
            {
                return CreateNewSave(savesDir);
            }

            var saveInput = Convert.ToInt32(line);
            return saves[saveInput];
        }

        private static DirectoryInfo CreateNewSave(DirectoryInfo savesDir)
        {
            Console.WriteLine("Enter name for new save:");
            var saveName = Console.ReadLine() ?? "NewSave";

            Console.WriteLine("Enter world generation:");

            var worldGens = Assembly.GetExecutingAssembly()
                .GetTypes()
                .Where(t =>
                    t.IsClass &&
                    !t.IsAbstract &&
                    t.IsSubclassOf(typeof(WorldGen)))
                .ToArray();

            for (int i = 0; i < worldGens.Length; i++)
            {
                Console.WriteLine($"[{i}] {worldGens[i].Name}");
            }

            var worldGenInput = Convert.ToInt32(Console.ReadLine());

            var saveDir = Directory.CreateDirectory(
                Path.Combine(savesDir.FullName, saveName));

            File.WriteAllText(
                Path.Combine(saveDir.FullName, worldGens[worldGenInput].FullName + ".worldgen"),
                string.Empty);

            return saveDir;
        }
    }
}
