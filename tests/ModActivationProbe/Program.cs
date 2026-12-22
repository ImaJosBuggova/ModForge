using System.Diagnostics;
using ModForge.Core.Network;
using ClientLoader = ModForge.Client.ModLoader;
using ServerLoader = ModForge.Server.ModLoader;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

if (args.Length == 0)
{
    string root = Path.GetFullPath("tests/ModActivationProbe");
    string work = Path.Combine(root, $"probe-{Guid.NewGuid():N}");
    try
    {
        string modDirectory = Path.Combine(work, "Mods", "Base");
        Directory.CreateDirectory(modDirectory);
        File.Copy("ModForge.Client/bin/Debug/net10.0/Mods/Base/Base.Client.dll", Path.Combine(modDirectory, "Base.Client.dll"));
        File.Copy("ModForge.Server/bin/Debug/net10.0/Mods/Base/Base.Server.dll", Path.Combine(modDirectory, "Base.Server.dll"));
        Directory.CreateDirectory(Path.Combine(work, "Mods", "Broken"));
        File.WriteAllText(Path.Combine(work, "Mods", "Broken", "Broken.dll"), "not an assembly");
        foreach (string phase in new[] { "disable", "reenable", "enabled" })
        {
            var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
            start.ArgumentList.Add(typeof(Program).Assembly.Location);
            start.ArgumentList.Add(phase);
            start.ArgumentList.Add(work);
            using var process = Process.Start(start) ?? throw new Exception("Could not start probe");
            process.WaitForExit();
            Check(process.ExitCode == 0, $"Probe phase {phase} failed");
        }
    }
    finally
    {
        if (Directory.Exists(work)) Directory.Delete(work, true);
    }
    Console.WriteLine("Mod activation probe passed.");
    return;
}

Directory.SetCurrentDirectory(args[1]);
ClientLoader.LoadMods("Mods");
var mod = ClientLoader.DiscoveredMods.Single(entry => entry.Id == "Base");
var broken = ClientLoader.DiscoveredMods.Single(entry => entry.Id == "Broken");
Check(broken.Error != null, "Broken mod was not reported");
ClientLoader.SetEnabled(broken, false);
try
{
    ClientLoader.SetEnabled(broken, true);
    throw new Exception("Unavailable mod was enabled");
}
catch (InvalidOperationException) { }
ServerLoader.LoadMods();

if (args[0] == "disable")
{
    Check(mod.Enabled && ClientLoader.TryGetItem("base:clock", out _), "Base item not loaded");
    Check(ClientLoader.ResolveEntityType(EntityProtocol.Sheep) != null, "Base entity not loaded");
    Check(ServerLoader.ResolveWorldGenerator("BaseMod.Server.FlatWorldGen") != null, "Server mod not loaded");
    ClientLoader.SetEnabled(mod, false);
    Check(!ClientLoader.TryGetItem("base:clock", out _), "Item cache was not invalidated");
    Check(ClientLoader.ResolveEntityType(EntityProtocol.Sheep) == null, "Entity cache was not invalidated");
    Check(ClientLoader.ResolveBlockType("BaseMod.Client.StoneBlock, Base.Client").FullName != "BaseMod.Client.StoneBlock",
        "Disabled assembly-qualified block still resolved");
    ServerLoader.LoadMods();
    Check(ServerLoader.ResolveWorldGenerator("BaseMod.Server.FlatWorldGen") == null, "Server ignored disabled state");
}
else if (args[0] == "reenable")
{
    Check(!mod.Enabled && !ClientLoader.TryGetItem("base:clock", out _), "Disabled state did not survive restart");
    Check(ServerLoader.ResolveWorldGenerator("BaseMod.Server.FlatWorldGen") == null, "Server ignored persisted state");
    ClientLoader.SetEnabled(mod, true);
    Check(ClientLoader.TryGetItem("base:clock", out _), "Item not restored after enabling");
    Check(ClientLoader.ResolveEntityType(EntityProtocol.Sheep) != null, "Entity not restored after enabling");
}
else if (args[0] == "enabled")
{
    Check(mod.Enabled && ClientLoader.TryGetItem("base:clock", out _), "Enabled state did not survive restart");
    Check(ServerLoader.ResolveWorldGenerator("BaseMod.Server.FlatWorldGen") != null, "Server ignored enabled state");
    string state = Path.Combine(mod.Root, ".modforge-disabled.json");
    string saved = File.ReadAllText(state);
    File.WriteAllText(state, "invalid json");
    try
    {
        ClientLoader.SetEnabled(mod, false);
        throw new Exception("Invalid state was overwritten");
    }
    catch (System.Text.Json.JsonException) { }
    Check(mod.Enabled && ClientLoader.TryGetItem("base:clock", out _), "Failed save changed active state");
    File.WriteAllText(state, saved);
    ClientLoader.SetEnabled(mod, false);
    File.Delete(Path.Combine(mod.Root, "Base", "Base.Client.dll"));
    try
    {
        ClientLoader.SetEnabled(mod, true);
        throw new Exception("Missing mod was enabled");
    }
    catch (InvalidOperationException) { }
    Check(!mod.Enabled, "Missing mod changed active state");
}
else throw new ArgumentException("Unknown probe phase");
