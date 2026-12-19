using System;
using System.IO;
using System.Reflection;
using ModForge.Client.Scenes;

string fixture = Path.Combine("tests", "SingleplayerSceneDeleteProbe", "fixture-" + Guid.NewGuid());
string root = Path.GetFullPath(Path.Combine(fixture, "Saves"));
string outside = Path.GetFullPath(Path.Combine(fixture, "outside"));
Directory.CreateDirectory(root);
Directory.CreateDirectory(outside);
var delete = typeof(SingleplayerScene).GetMethod("DeleteSave", BindingFlags.Static | BindingFlags.NonPublic);
if (delete == null) throw new Exception("DeleteSave not found");

void Delete(string path) => delete.Invoke(null, new object[] { root, path });
void Reject(string path)
{
    try { Delete(path); }
    catch (TargetInvocationException error) when (error.InnerException is IOException) { return; }
    throw new Exception("Expected deletion to be rejected: " + path);
}

try
{
    string world = Path.Combine(root, "World");
    string nested = Path.Combine(world, "nested");
    Directory.CreateDirectory(nested);
    File.WriteAllText(Path.Combine(nested, "data"), "save");
    File.WriteAllText(Path.Combine(outside, "keep"), "outside");
    Reject(root);
    Reject(outside);
    Reject(nested);
    Reject(Path.Combine(root, "..", "outside"));

    if (!OperatingSystem.IsWindows())
    {
        string link = Path.Combine(root, "link");
        Directory.CreateSymbolicLink(link, outside);
        Reject(link);
        Directory.CreateSymbolicLink(Path.Combine(world, "outside-link"), outside);
    }

    Delete(world);
    if (Directory.Exists(world) || !File.Exists(Path.Combine(outside, "keep")))
        throw new Exception("Deletion affected the wrong files");
    Reject(world);
    Console.WriteLine("Singleplayer deletion checks passed.");
}
finally
{
    Directory.Delete(fixture, true);
}
