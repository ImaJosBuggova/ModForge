using System.Text.Json;

namespace ModForge.Core;

/// <summary>Activation is stored per mod directory; DLLs in a subdirectory form one mod.</summary>
public static class ModActivation
{
    private const string StateFile = ".modforge-disabled.json";

    public static string IdForFile(string root, string file)
    {
        string relative = Path.GetRelativePath(root, file);
        int separator = relative.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
        return separator < 0 ? relative : relative[..separator];
    }

    public static HashSet<string> ReadDisabled(string root)
    {
        string path = Path.Combine(root, StateFile);
        if (!File.Exists(path)) return new HashSet<string>(StringComparer.Ordinal);
        var ids = JsonSerializer.Deserialize<string[]>(File.ReadAllText(path))
            ?? throw new InvalidDataException($"Invalid mod activation state: {path}");
        if (ids.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException($"Invalid mod activation state: {path}");
        return new HashSet<string>(ids, StringComparer.Ordinal);
    }

    public static void SetEnabled(string root, string id, bool enabled)
    {
        var disabled = ReadDisabled(root);
        if (enabled) disabled.Remove(id);
        else disabled.Add(id);
        string path = Path.Combine(root, StateFile);
        string temporary = Path.Combine(root, $".modforge-disabled-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(disabled.Order(StringComparer.Ordinal)));
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
