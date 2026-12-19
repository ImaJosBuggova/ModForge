namespace ModForge.Core;

public static class ItemIds
{
    // Block item IDs are "mod:name", e.g. ModForge.Client.Mods.Base.StoneBlock -> "base:stone".
    // The mod is the namespace segment after "Mods" ("base" for the host's own blocks, otherwise the root namespace).
    public static string ForBlock(string blockType)
    {
        string[] parts = blockType.Split('.');
        string name = parts[^1].EndsWith("Block", StringComparison.Ordinal) && parts[^1].Length > 5 ? parts[^1][..^5] : parts[^1];
        int mods = Array.IndexOf(parts, "Mods");
        string mod = mods >= 0 && mods + 1 < parts.Length - 1 ? parts[mods + 1]
            : parts.Length > 1 && parts[0] != "ModForge" ? parts[0] : "base";
        return $"{mod}:{name}".ToLowerInvariant();
    }
}
