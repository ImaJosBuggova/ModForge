using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Xml.Schema;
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
Console.WriteLine("[N] Create new save");

for (int i = 0; i < saves.Length; i++) Console.WriteLine($"[{i}] {saves[i].Name}");

var line = Console.ReadLine() ?? throw new Exception("Value must be selected");

if(line.Equals("N", StringComparison.OrdinalIgnoreCase))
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
    var saveInput = Convert.ToInt32(line);
    saveDir = saves[saveInput];
}

// Start server
new Server(7777, saveDir).Start();