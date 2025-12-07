using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using Microsoft.EntityFrameworkCore.Internal;
using ModForge.Server;
using ModForge.Server.Model;

// TODO: get arguments for port & save directory

// TODO: Load mods (Directory.CreateDirectory("Mods"); ...)

// create or load save directory
DirectoryInfo saveDir;

var savesDir = Directory.CreateDirectory("Saves");
var saves = savesDir.GetDirectories();

Console.WriteLine("Select save:");
Console.WriteLine("0: Create new save");

for (int i = 0; i < saves.Length; i++) Console.WriteLine($"{i + 1}: {saves[i].Name}");

var saveInput = Convert.ToInt32(Console.ReadLine());

if (saveInput == 0)
{
    Console.WriteLine("Enter name for new save:");
    var saveName = Console.ReadLine() ?? "NewSave";
    
    Console.WriteLine("Enter world generation:");
    Type[] worldGens = [.. Assembly.GetExecutingAssembly().GetTypes().Where(t => t.IsClass && !t.IsAbstract && t.IsSubclassOf(typeof(WorldGen)))];
    for(int j = 0; j < worldGens.Length; j++)
    {
        Console.WriteLine($"{j}: {worldGens[j].Name}");
    }

    var worldGenInput = Convert.ToInt32(Console.ReadLine());

    saveDir = Directory.CreateDirectory(Path.Combine(savesDir.FullName, saveName));
    
    File.WriteAllText(Path.Combine(saveDir.FullName, worldGens[worldGenInput].FullName + ".worldgen"), "");
}
else
{
    saveDir = saves[saveInput];
}

// Start server
new Server(7777, saveDir).Start();