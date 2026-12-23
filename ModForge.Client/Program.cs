using ModForge.Client;
using ModForge.Client.Scenes;

GameSettings.Load();
GraphicsSelection.ApplyStartupSelection(GameSettings.Current.GraphicsDevice);
ModLoader.LoadMods("Mods");

using var game = new ModForge.Client.ModForge();

game.Scene = new MenuScene(game);

//game.Add(new MenuScene(game));

game.Run();
