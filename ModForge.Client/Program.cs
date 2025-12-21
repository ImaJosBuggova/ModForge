using ModForge.Client;
using ModForge.Client.Scenes;

ModLoader.LoadMods("Mods");

using var game = new ModForge.Client.ModForge();

game.Add(new MenuScene(game));

game.Run();
