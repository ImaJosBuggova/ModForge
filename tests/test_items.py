import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[1]
CLIENT = ROOT / "ModForge.Client" / "ModForge.Client.csproj"


class ItemTests(unittest.TestCase):
    def test_discovery_providers_and_base_items(self):
        subprocess.run(["dotnet", "build", str(CLIENT), "-v:q", "-p:BuildLocalServer=false"],
                       check=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)
            client_reference = escape(str(CLIENT))
            project = f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><ProjectReference Include="{client_reference}" AdditionalProperties="BuildLocalServer=false;BuildBaseMods=false" /></ItemGroup>
</Project>'''
            plugin = path / "plugin"
            plugin.mkdir()
            (plugin / "Plugin.csproj").write_text(project)
            (plugin / "CustomItems.cs").write_text('''using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Rendering;
using ModForge.Client.Scenes;
using ModForge.Client;
public sealed class CustomProvider : IItemProvider
{
    public void RegisterItems(ItemRegistry registry) => registry.Register(new CustomItem());
}
public sealed class BrokenProvider : IItemProvider
{
    public void RegisterItems(ItemRegistry registry) => throw new System.Exception("broken provider");
}
public sealed class CustomItem : ItemDefinition
{
    public static int Instances;
    public static int Uses;
    public CustomItem() => Instances++;
    public override string Id => "example:custom";
    public override string Name => "Custom";
    public override string Icon => "C";
    public override Color Color => Color.White;
    public override void Use(GameScene scene) => Uses++;
}
public sealed class AutoItem : ItemDefinition
{
    public override string Id => "example:auto";
    public override string Name => "Automatic";
    public override string Icon => "A";
    public override Color Color => Color.White;
    public override void Use(GameScene scene) { }
}
public sealed class DuplicateItem : ItemDefinition
{
    public override string Id => "example:auto";
    public override string Name => "Duplicate";
    public override string Icon => "D";
    public override Color Color => Color.White;
    public override void Use(GameScene scene) { }
}
public sealed class BrokenItem : ItemDefinition
{
    public BrokenItem() => throw new System.Exception("broken item");
    public override string Id => "example:broken";
    public override string Name => "Broken";
    public override string Icon => "B";
    public override Color Color => Color.White;
    public override void Use(GameScene scene) { }
}
public sealed class NoDefaultItem : ItemDefinition
{
    public NoDefaultItem(int value) => throw new System.Exception("must not construct");
    public override string Id => "example:no-default";
    public override string Name => "No default";
    public override string Icon => "N";
    public override Color Color => Color.White;
    public override void Use(GameScene scene) { }
}
public sealed class CustomWeather : IWeatherProvider
{
    public void RegisterWeather(WeatherRenderer renderer)
    {
        renderer.Register("example:storm", new StormEffect());
        renderer.Register("example:rain", new RainWeatherEffect(renderer.GraphicsDevice));
    }
}
public sealed class BrokenWeatherProvider : IWeatherProvider
{
    public void RegisterWeather(WeatherRenderer renderer) => throw new System.Exception("broken weather provider");
}
[WeatherEffect("example:storm-auto")]
public sealed class StormEffect : IWeatherEffect
{
    public static int Instances;
    public static int Updates;
    public static int Draws;
    public StormEffect() => Instances++;
    public void Update(GameTime time, Camera camera) => Updates++;
    public void Draw(Camera camera) => Draws++;
    public void Dispose() { }
}
[WeatherEffect("example:auto-weather")]
public sealed class AutoWeather : IWeatherEffect
{
    public static int Updates;
    public static int Draws;
    public void Update(GameTime time, Camera camera) => Updates++;
    public void Draw(Camera camera) => Draws++;
    public void Dispose() { }
}
[WeatherEffect("example:graphics-weather")]
public sealed class GraphicsWeather : IWeatherEffect
{
    public static int Updates;
    public GraphicsWeather(Microsoft.Xna.Framework.Graphics.GraphicsDevice device)
    {
        if (device == null) throw new System.Exception("Missing graphics device");
    }
    public void Update(GameTime time, Camera camera) => Updates++;
    public void Draw(Camera camera) { }
    public void Dispose() { }
}
[WeatherEffect("rain")]
public sealed class DuplicateRain : IWeatherEffect
{
    public static int Instances;
    public DuplicateRain() => Instances++;
    public void Update(GameTime time, Camera camera) { }
    public void Draw(Camera camera) { }
    public void Dispose() { }
}
[WeatherEffect("example:broken-weather")]
public sealed class BrokenWeather : IWeatherEffect
{
    public BrokenWeather() => throw new System.Exception("broken weather");
    public void Update(GameTime time, Camera camera) { }
    public void Draw(Camera camera) { }
    public void Dispose() { }
}
[WeatherEffect("INVALID")]
public sealed class InvalidWeather : IWeatherEffect
{
    public static int Instances;
    public InvalidWeather() => Instances++;
    public void Update(GameTime time, Camera camera) { }
    public void Draw(Camera camera) { }
    public void Dispose() { }
}
''')
            subprocess.run(["dotnet", "build", str(plugin / "Plugin.csproj"), "-v:q",
                            "-p:BuildLocalServer=false", "-p:BuildBaseMods=false"], check=True,
                           stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
            mods = path / "mods" / "custom"
            mods.mkdir(parents=True)
            shutil.copy(plugin / "bin/Debug/net10.0/Plugin.dll", mods)
            base = ROOT / "ModForge.Client/bin/Debug/net10.0/Mods/Base/Base.Client.dll"
            shutil.copy(base, mods)

            runner = path / "runner"
            runner.mkdir()
            (runner / "Runner.csproj").write_text(project.replace('<TargetFramework>', '<OutputType>Exe</OutputType><TargetFramework>'))
            (runner / "Program.cs").write_text('''using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ModForge.Client;
using ModForge.Client.Items;
using ModForge.Client.Rendering;
using ModForge.Client.World;
using ModForge.Client.Scenes;
using ModForge.Core;
using ModForge.Core.Network;
using Microsoft.Xna.Framework;
ModLoader.LoadMods(args[0]);
var registry = ModLoader.CreateItemRegistry();
foreach (var id in new[] { "base:survey", "base:clock", "base:signal", "base:sword", "base:bow", "base:arrow", "example:custom", "example:auto",
    "ModForge.Client.Blocks.BasicBlock", "ModForge.Client.Mods.Base.GrassBlock", "ModForge.Client.Mods.Base.DirtBlock", "ModForge.Client.Mods.Base.StoneBlock" })
    if (!registry.TryGet(id, out _)) throw new Exception("Missing " + id);
var item = registry.Items.Single(item => item.Id == "example:custom");
item.Use(null);
if ((int)item.GetType().GetField("Uses").GetValue(null) != 1) throw new Exception("Use callback not invoked");
if ((int)item.GetType().GetField("Instances").GetValue(null) != 1) throw new Exception("Provider item constructed twice");
if (registry.Items.Single(candidate => candidate.Id == "example:auto").GetType().Name != "AutoItem")
    throw new Exception("Duplicate item ordering is not deterministic");
try { registry.Register(item); throw new Exception("Duplicate ID accepted"); }
catch (ArgumentException) { }
if (registry.Items.Count != 12) throw new Exception("Unexpected item count");
var repeated = ModLoader.CreateItemRegistry();
if (!registry.Items.Select(candidate => candidate.Id).SequenceEqual(repeated.Items.Select(candidate => candidate.Id)))
    throw new Exception("Item ordering changed between discovery runs");
using (var game = new ModForge.Client.ModForge())
{
    game.Scene = new WeatherProbeScene(game);
    game.Run();
}
TcpListener listener = null;
for (int port = 20000; port < 32768; port++)
{
    listener = new TcpListener(IPAddress.Loopback, port);
    try { listener.Start(); break; }
    catch (SocketException) { listener = null; }
}
if (listener == null) throw new Exception("No test port available");
Client.Connect("127.0.0.1", (short)((IPEndPoint)listener.LocalEndpoint).Port, "Tester");
using var peer = listener.AcceptTcpClient();
peer.ReceiveTimeout = 5000;
var stream = peer.GetStream();
if (stream.HandlePacket()?.Code != 0) throw new Exception("Missing login");
if (ItemActions.SendChat(" /time set day") || ItemActions.SendChat("bad\\nmessage") ||
    ItemActions.SendChat(new string('x', ChatProtocol.MaxMessageBytes + 1)))
    throw new Exception("Unsafe chat accepted");
if (!ItemActions.SendChat(" Position: 1, 2, 3 ")) throw new Exception("Chat rejected");
var packet = stream.HandlePacket();
if (packet?.Code != ChatProtocol.ClientMessage || Encoding.UTF8.GetString(packet.Data) != "Position: 1, 2, 3")
    throw new Exception("Invalid chat packet");
Client.Disconnect();
listener.Stop();

public sealed class WeatherProbeScene(ModForge.Client.ModForge game) : Scene(game)
{
    private int frames;
    private WeatherTracker weather;
    public override void Initialize()
    {
        base.Initialize();
        weather = new WeatherTracker();
        var renderer = new WeatherRenderer(this, Camera, weather);
        ModLoader.RegisterWeatherEffects(renderer);
        weather.Process(new NetworkPacket(WeatherData.PacketCode, new WeatherData { Type = "example:storm" }.Serialize()));
        Add(renderer);
    }
    public override void Update(GameTime time)
    {
        frames++;
        if (frames == 4) weather.Process(new NetworkPacket(WeatherData.PacketCode, new WeatherData { Type = "example:auto-weather" }.Serialize()));
        if (frames == 8) weather.Process(new NetworkPacket(WeatherData.PacketCode, new WeatherData { Type = "example:graphics-weather" }.Serialize()));
        if (frames < 12) return;
        var plugin = ModLoader.Mods.First(assembly => assembly.GetType("StormEffect") != null);
        var effect = plugin.GetType("StormEffect");
        if ((int)effect.GetField("Updates").GetValue(null) == 0 || (int)effect.GetField("Draws").GetValue(null) == 0 ||
            (int)effect.GetField("Instances").GetValue(null) != 1)
            throw new Exception("Weather provider was not invoked");
        effect = plugin.GetType("AutoWeather");
        if ((int)effect.GetField("Updates").GetValue(null) == 0 || (int)effect.GetField("Draws").GetValue(null) == 0)
            throw new Exception("Automatic weather was not invoked");
        if ((int)plugin.GetType("GraphicsWeather").GetField("Updates").GetValue(null) == 0 ||
            (int)plugin.GetType("DuplicateRain").GetField("Instances").GetValue(null) != 0 ||
            (int)plugin.GetType("InvalidWeather").GetField("Instances").GetValue(null) != 0)
            throw new Exception("Weather constructor discovery failed");
        Game.Exit();
    }
}
''')
            environment = os.environ.copy()
            environment.update(SDL_VIDEODRIVER="offscreen", SDL_AUDIODRIVER="dummy", XDG_CONFIG_HOME=str(path / "config"))
            subprocess.run(["dotnet", "run", "--project", str(runner / "Runner.csproj"),
                            "-p:BuildLocalServer=false", "-p:BuildBaseMods=false", "--", str(path / "mods")],
                           check=True, timeout=90, env=environment)


if __name__ == "__main__":
    unittest.main()