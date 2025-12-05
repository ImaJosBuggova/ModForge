using ModForge.Client;

ModLoader.LoadMods("Mods");

using var game = new ModForge.Client.ModForge();
game.Run();
