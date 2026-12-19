using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using ModForge.Client;
using ModForge.Client.GUI;
using ModForge.Client.Scenes;

string work = Path.GetFullPath($"tests/ModsMenuProbe/probe-{Guid.NewGuid():N}");
try
{
    string modDirectory = Path.Combine(work, "Base");
    Directory.CreateDirectory(modDirectory);
    File.Copy("ModForge.Client/bin/Debug/net10.0/Mods/Base/Base.Client.dll", Path.Combine(modDirectory, "Base.Client.dll"));
    ModLoader.LoadMods(work);
    using var game = new ModForge.Client.ModForge();
    game.Content.RootDirectory = Path.GetFullPath("ModForge.Client/bin/Debug/net10.0/Content");
    game.Scene = new ModsMenuScene(game);
    game.Components.Add(new MenuCheck(game));
    game.Run();
}
finally
{
    if (Directory.Exists(work)) Directory.Delete(work, true);
}

sealed class MenuCheck(ModForge.Client.ModForge game) : GameComponent(game)
{
    public override void Update(GameTime time)
    {
        var list = game.Components.OfType<ScrollableList<ModLoader.DiscoveredMod>>().Single();
        var mod = list.Items.Single(item => item.Id == "Base");
        var row = (GUIElement)list.Single(element => element.GetType().Name == "ModRow");
        if (row.Bounds != list.GetItemBounds(0) || !game.IsMouseVisible || game.LockMouse)
            throw new Exception("Mod row or menu state is incorrect");
        var toggle = row.GetType().GetMethod("Toggle", BindingFlags.NonPublic | BindingFlags.Instance);
        toggle.Invoke(row, null);
        if (mod.Enabled || ModLoader.TryGetItem("base:clock", out _))
            throw new Exception("Row did not disable the mod");
        toggle.Invoke(row, null);
        if (!mod.Enabled || !ModLoader.TryGetItem("base:clock", out _))
            throw new Exception("Row did not enable the mod");
        var back = game.Components.OfType<Button>().Single(button => button.Text == "Back");
        ((Action)typeof(Button).GetField("OnClick", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(back)).Invoke();
        if (game.Scene is not MenuScene) throw new Exception("Back did not return to main menu");
        game.Exit();
    }
}
