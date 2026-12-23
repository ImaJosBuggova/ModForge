import html
import json
import os
import shutil
import socket
import sqlite3
import subprocess
import tempfile
import time
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SERVER = ROOT / "ModForge.Server" / "bin" / "Debug" / "net10.0" / "ModForge.Server.dll"
CLIENT = ROOT / "ModForge.Client" / "ModForge.Client.csproj"


class SingleplayerStartupTests(unittest.TestCase):
    def test_server_exits_when_parent_pipe_closes(self):
        with tempfile.TemporaryDirectory() as temporary:
            directory = Path(temporary)
            save = directory / "World"
            save.mkdir()
            (save / "ModForge.Server.World.BaseWorldGen.worldgen").touch()
            with socket.socket() as reservation:
                reservation.bind(("127.0.0.1", 0))
                port = reservation.getsockname()[1]
            server = subprocess.Popen(["dotnet", str(SERVER), "--save", str(save), "--port", str(port)],
                                      cwd=directory, stdin=subprocess.PIPE, stdout=subprocess.DEVNULL,
                                      stderr=subprocess.PIPE, text=True)
            try:
                deadline = time.monotonic() + 15
                while not (save / "data.db").exists():
                    if server.poll() is not None or time.monotonic() >= deadline:
                        self.fail("Local server did not start")
                    time.sleep(0.05)
                server.stdin.close()
                server.wait(timeout=10)
                self.assertEqual(server.returncode, 0, server.stderr.read())
                self.assertTrue((save / "world-time.json").exists())
            finally:
                if server.poll() is None:
                    server.kill()
                    server.wait()
                if not server.stdin.closed:
                    server.stdin.close()
                server.stderr.close()

    def test_bundled_server_uses_user_saves(self):
        with tempfile.TemporaryDirectory() as temporary:
            directory = Path(temporary)
            config = directory / "config"
            save = config / "ModForge" / "Saves" / "World"
            save.mkdir(parents=True)
            (save / "ModForge.Server.World.BaseWorldGen.worldgen").touch()
            project = directory / "BundledCheck.csproj"
            project.write_text(
                '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                '<OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>'
                '</PropertyGroup><ItemGroup><ProjectReference Include="'
                + html.escape(str(CLIENT), quote=True) + '" /></ItemGroup></Project>'
            )
            (directory / "Program.cs").write_text('''
using System;
using ModForge.Client;
using ModForge.Client.Scenes;
using ModForge.Client.GUI;
using ModForge.Client.Entities;
using ModForge.Client.Items;
using ModForge.Client.Rendering;
using ModForge.Client.Blocks;
using ModForge.Client.World;
using ModForge.Core;
using ModForge.Core.Network;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Reflection;
using System.Linq;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;

if (SingleplayerSession.SavesDirectory != args[0]) throw new Exception("Wrong save directory");
ModLoader.LoadMods("Mods");
using var game = new ModForge.Client.ModForge();
GameSettings.Current.Username = "Čarobnjak 42";
GameSettings.Current.RenderDistance = 4;
GameSettings.Current.UpdateDistance = 3;
var session = new SingleplayerSession(game);
session.StartAsync(System.IO.Path.Combine(args[0], "World")).GetAwaiter().GetResult();
if (!Client.IsConnected) throw new Exception("Bundled server did not connect");
var scene = new GameScene(game, loadInitialChunks: true);
game.Scene = new MenuScene(game);
game.Components.Add(new NameCheck(game, scene, session));
game.Run();
session.Stop();

sealed class NameCheck(ModForge.Client.ModForge game, GameScene scene, SingleplayerSession session) : GameComponent(game)
{
    private int frames;
    public override void Update(GameTime gameTime)
    {
        if (++frames < 3) return;
        var input = game.Components.OfType<TextInput>().Single();
        typeof(TextInput).GetField("_focused", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(input, true);
        input.Text = "";
        var text = typeof(TextInput).GetMethod("OnTextInput", BindingFlags.NonPublic | BindingFlags.Instance);
        foreach (char character in "Čarobnjak 42")
            text.Invoke(input, new object[] { game.Window, new TextInputEventArgs(character, Keys.None) });
        if (input.Text != "Čarobnjak 42" || GameSettings.Current.Username != input.Text)
            throw new Exception("Username text input failed");
        game.Scene = new SingleplayerScene(game);
        game.Components.Add(new MenuCheck(game, scene, session));
    }
}

sealed class MenuCheck(ModForge.Client.ModForge game, GameScene scene, SingleplayerSession session) : GameComponent(game)
{
    private int frames;
    public override void Update(GameTime gameTime)
    {
        if (++frames < 5) return;
        game.Scene = scene;
        game.Components.Add(new SceneCheck(game, scene, session));
    }
}

sealed class SceneCheck(ModForge.Client.ModForge game, GameScene scene, SingleplayerSession session) : GameComponent(game)
{
    private readonly System.Diagnostics.Stopwatch deadline = System.Diagnostics.Stopwatch.StartNew();
    private bool initialLoadingChecked;
    private bool sawLoading;
    private int readyFrames;
    private bool sent;
    private bool sentAccents;
    private bool sentWeather;
    private bool testedItem;
    private bool testedHand;
    private bool testedArrow;
    private bool inventorySwapRequested;
    private bool inventoryTested;
    private int distanceStage;
    private bool testedChunkMesh;
    private int blockStage;
    private Vector3 placedPosition;
    private Quaternion beforeBlockRotation;
    private int previousBlockHealth = 20;
    private bool waitingForBlockHealth;
    private readonly System.Diagnostics.Stopwatch miningClock = new();
    private bool sleeperCreated;
    private TcpClient combatTarget;
    private int combatStep;
    private int targetHealth = 20;
    private readonly System.Diagnostics.Stopwatch combatClock = new();
    private bool inspectRequested;
    private bool sleeperReconnected;
    private int sleeperFrames;
    private TcpClient returningPlayer;
    public override void Update(GameTime gameTime)
    {
        if (deadline.Elapsed.TotalSeconds > 75) throw new Exception($"Game scene timed out: loading={scene.IsLoading} block={blockStage}, placed={placedPosition}, blockHealth={previousBlockHealth}, selected={scene.Player.SelectedBlock?.Position}, count={scene.Inventory.Own?.Slots[6]?.Count}, combat={combatStep}, health={targetHealth}, sleeper={sleeperCreated}, inspect={inspectRequested}");
        if (scene.IsLoading)
        {
            sawLoading = true;
            if (!scene.IsPaused || game.LockMouse) throw new Exception("Gameplay must be disabled while loading");
            return;
        }
        if (!initialLoadingChecked)
        {
            if (!sawLoading || !scene.OfType<WorldLoadingOverlay>().Any())
                throw new Exception("Singleplayer did not show its loading overlay");
            if (scene.InitialChunksReady != GameScene.InitialChunkCount)
                throw new Exception("Loading ended before the initial chunks were ready");
            initialLoadingChecked = true;
        }
        if (scene.HasInitialState && scene.WorldTime.HasTime && scene.IsChunkReady(scene.Player.Position))
        {
            if (distanceStage < 5)
            {
                var radius = (int)typeof(GameScene).GetField("currentRenderDistance", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(scene);
                var position = scene.Player.Position;
                var distant = new Vector3(((float)Math.Floor(position.X / 16) + 3) * 16 + 8,
                    ((float)Math.Floor(position.Y / 16) + 1) * 16 + 8,
                    (float)Math.Floor(position.Z / 16) * 16 + 8);
                if (distanceStage == 0)
                {
                    GameSettings.Current.RenderDistance = 3;
                    distanceStage = 1;
                }
                else if (distanceStage == 1 && radius == 3 && scene.IsChunkReady(distant))
                {
                    GameSettings.Current.RenderDistance = 2;
                    distanceStage = 2;
                }
                else if (distanceStage == 2 && radius == 2 && !scene.IsChunkReady(distant))
                {
                    GameSettings.Current.RenderDistance = 20;
                    distanceStage = 3;
                }
                else if (distanceStage == 3 && radius == 20)
                {
                    if (scene.Camera.FarPlane < 450) throw new Exception("Camera clips distant chunks");
                    GameSettings.Current.RenderDistance = 2;
                    distanceStage = 4;
                }
                else if (distanceStage == 4 && radius == 2) distanceStage = 5;
                return;
            }
            if (!testedChunkMesh)
            {
                var meshField = typeof(Chunk).GetField("mesh", BindingFlags.NonPublic | BindingFlags.Instance);
                var chunk = scene.OfType<Chunk>().FirstOrDefault(candidate => meshField.GetValue(candidate) != null &&
                    candidate.OfType<Block>().Any(block => !block.IsTransparent && block is IChunkBatchedBlock));
                if (chunk == null) return;
                var block = chunk.OfType<Block>().First(candidate => candidate is IChunkBatchedBlock &&
                    !candidate.IsTransparent && candidate.GetType().IsDefined(typeof(ChunkBatchedAttribute), false));
                if (game.Components.Contains(block)) throw new Exception("Batched blocks must not be individual components");
                var cameraPosition = scene.Camera.Position;
                var cameraRotation = scene.Camera.Rotation;
                float cameraZ = chunk.Octree.Bounds.Max.Z + 8;
                scene.Camera.Position = new Vector3(block.Position.X,
                    block.Position.Y + (cameraZ - block.Position.Z) * 0.48f, cameraZ);
                scene.Camera.Rotation = new Quaternion(-0.45f, 0, 0, 0);
                scene.ViewFrustum.Matrix = scene.Camera.View * scene.Camera.Projection;
                scene.Draw(gameTime);
                var oldTargets = game.GraphicsDevice.GetRenderTargets();
                using var target = new RenderTarget2D(game.GraphicsDevice, 320, 240, false, SurfaceFormat.Color, DepthFormat.Depth24);
                game.GraphicsDevice.SetRenderTarget(target);
                game.GraphicsDevice.Clear(Color.Black);
                chunk.Draw(gameTime);
                var pixels = new Color[320 * 240];
                target.GetData(pixels);
                if (!pixels.Any(pixel => pixel.R > 0 || pixel.G > 0 || pixel.B > 0))
                    throw new Exception("Chunk mesh did not render");
                scene.Camera.Rotation = new Quaternion(-0.45f, MathHelper.Pi, 0, 0);
                scene.ViewFrustum.Matrix = scene.Camera.View * scene.Camera.Projection;
                game.GraphicsDevice.Clear(Color.Black);
                chunk.Draw(gameTime);
                target.GetData(pixels);
                if (pixels.Any(pixel => pixel.R > 0 || pixel.G > 0 || pixel.B > 0))
                    throw new Exception("Off-screen chunk was not culled");
                game.GraphicsDevice.SetRenderTargets(oldTargets);
                scene.Camera.Position = cameraPosition;
                scene.Camera.Rotation = cameraRotation;
                scene.ViewFrustum.Matrix = scene.Camera.View * scene.Camera.Projection;
                testedChunkMesh = true;
                return;
            }
            if (blockStage < 3)
            {
                if (scene.Inventory.Own == null) return;
                var combat = typeof(GameScene).GetMethod("HandleCombatInput", BindingFlags.NonPublic | BindingFlags.Instance);
                if (blockStage == 0)
                {
                    int slot = Array.FindIndex(scene.Inventory.Own.Slots, 0, 10,
                        item => item?.ItemId == "base:dirt");
                    if (slot < 0) throw new Exception("Starter block missing");
                    typeof(PlayerHUD).GetField("selectedSlot", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(scene.PlayerHUD, slot);
                    beforeBlockRotation = scene.Camera.Rotation;
                    scene.Camera.Rotation = new Quaternion(-0.75f, 0, 0, 0);
                    scene.Player.Update(new GameTime(gameTime.TotalGameTime, TimeSpan.Zero));
                    if (scene.Player.SelectedBlock == null) return;
                    placedPosition = scene.Player.SelectedBlock.Position + Vector3.Up;
                    combat.Invoke(scene, new object[] { false, true });
                    blockStage = 1;
                    return;
                }
                var placed = scene.OfType<Chunk>().SelectMany(chunk => chunk.OfType<Block>())
                    .FirstOrDefault(block => block.Position == placedPosition);
                if (blockStage == 1)
                {
                    if (placed == null || scene.Inventory.Own.Slots[6]?.Count != 19) return;
                    if (placed.Health.Value != 20) throw new Exception("New block health is incorrect");
                    miningClock.Restart();
                    blockStage = 2;
                    return;
                }
                if (placed == null)
                {
                    if (scene.Inventory.Own.Slots[6]?.Count != 20) return;
                    scene.Camera.Rotation = beforeBlockRotation;
                    blockStage = 3;
                    return;
                }
                if (placed.Health.Value < previousBlockHealth)
                {
                    previousBlockHealth = placed.Health.Value;
                    waitingForBlockHealth = false;
                }
                if (waitingForBlockHealth && miningClock.Elapsed.TotalSeconds >= 1.5)
                    waitingForBlockHealth = false;
                if (!waitingForBlockHealth && miningClock.Elapsed.TotalSeconds >= 0.2)
                {
                    scene.Player.Update(new GameTime(gameTime.TotalGameTime, TimeSpan.Zero));
                    if (scene.Player.SelectedBlock?.Position != placedPosition) throw new Exception("Placed block is not selectable");
                    combat.Invoke(scene, new object[] { true, false });
                    miningClock.Restart();
                    waitingForBlockHealth = true;
                }
                return;
            }
            if (!inventoryTested)
            {
                if (scene.Inventory.Own == null) return;
                var handle = typeof(InventoryController).GetMethod("HandleInput", BindingFlags.NonPublic | BindingFlags.Instance);
                var slotBounds = typeof(InventoryController).GetMethod("SlotBounds", BindingFlags.NonPublic | BindingFlags.Instance);
                if (!inventorySwapRequested)
                {
                    handle.Invoke(scene.Inventory, new object[] { new KeyboardState(), new MouseState(), true });
                    handle.Invoke(scene.Inventory, new object[] { new KeyboardState(Keys.Tab), new MouseState(), true });
                    if (!scene.Inventory.IsOpen || !scene.IsPaused || !game.IsMouseVisible || game.LockMouse)
                        throw new Exception("Tab did not open inventory and capture input");
                    foreach (int slot in new[] { 0, 10 })
                    {
                        var bounds = (Rectangle)slotBounds.Invoke(scene.Inventory, new object[] { slot });
                        var pressed = new MouseState(bounds.Center.X, bounds.Center.Y, 0, ButtonState.Pressed,
                            ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
                        var released = new MouseState(bounds.Center.X, bounds.Center.Y, 0, ButtonState.Released,
                            ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
                        handle.Invoke(scene.Inventory, new object[] { new KeyboardState(), pressed, true });
                        handle.Invoke(scene.Inventory, new object[] { new KeyboardState(), released, true });
                    }
                    inventorySwapRequested = true;
                    return;
                }
                if (scene.Inventory.Own.Slots[10]?.ItemId != "base:survey") return;
                handle.Invoke(scene.Inventory, new object[] { new KeyboardState(Keys.Escape), new MouseState(), true });
                if (scene.Inventory.IsOpen || !scene.IsPaused || !game.LockMouse)
                    throw new Exception("Escape did not close inventory safely");
                inventoryTested = true;
                return;
            }
            if (!sent)
            {
                var keyboard = typeof(GameChat).GetMethod("HandleKeyboard", BindingFlags.NonPublic | BindingFlags.Instance);
                var text = typeof(GameChat).GetMethod("OnTextInput", BindingFlags.NonPublic | BindingFlags.Instance);
                keyboard.Invoke(scene.Chat, new object[] { new KeyboardState(Keys.Enter), true });
                if (!scene.Chat.IsOpen || !scene.IsPaused) throw new Exception("Chat did not capture input");
                foreach (char character in "/time set noon")
                    text.Invoke(scene.Chat, new object[] { game.Window, new TextInputEventArgs(character, Keys.None) });
                keyboard.Invoke(scene.Chat, new object[] { new KeyboardState(), true });
                keyboard.Invoke(scene.Chat, new object[] { new KeyboardState(Keys.Enter), true });
                if (scene.Chat.IsOpen) throw new Exception("Chat did not close after sending");
                sent = true;
            }
            if (sent && scene.WorldTime.NormalizedTime >= 0.5 && scene.WorldTime.NormalizedTime < 0.51)
            {
                if (!sentAccents)
                {
                    var font = (SpriteFont)typeof(GameChat).GetField("font", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(scene.Chat);
                    if (!"čćžšđ".All(font.Characters.Contains)) throw new Exception("Missing accented font characters");
                    var keyboard = typeof(GameChat).GetMethod("HandleKeyboard", BindingFlags.NonPublic | BindingFlags.Instance);
                    var text = typeof(GameChat).GetMethod("OnTextInput", BindingFlags.NonPublic | BindingFlags.Instance);
                    keyboard.Invoke(scene.Chat, new object[] { new KeyboardState(), true });
                    keyboard.Invoke(scene.Chat, new object[] { new KeyboardState(Keys.Enter), true });
                    foreach (char character in "čćžšđ")
                        text.Invoke(scene.Chat, new object[] { game.Window, new TextInputEventArgs(character, Keys.None) });
                    keyboard.Invoke(scene.Chat, new object[] { new KeyboardState(), true });
                    keyboard.Invoke(scene.Chat, new object[] { new KeyboardState(Keys.Enter), true });
                    sentAccents = true;
                }
                var messages = (List<(string Text, double Time)>)typeof(GameChat)
                    .GetField("messages", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(scene.Chat);
                if (!testedItem && !scene.IsPaused)
                {
                    if (scene.Inventory.Own == null) return;
                    int slot = Array.FindIndex(scene.Inventory.Own.Slots, item => item?.ItemId == "base:clock");
                    if (slot < 0 || slot >= 10) throw new Exception("Base clock missing from hotbar");
                    typeof(PlayerHUD).GetField("selectedSlot", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(scene.PlayerHUD, slot);
                    typeof(PlayerHUD).GetField("lastScrollValue", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(scene.PlayerHUD, Mouse.GetState().ScrollWheelValue);
                    var current = typeof(InputManager).GetField("currentMouse", BindingFlags.NonPublic | BindingFlags.Instance);
                    var previous = typeof(InputManager).GetField("previousMouse", BindingFlags.NonPublic | BindingFlags.Instance);
                    previous.SetValue(scene.InputManager, new MouseState());
                    current.SetValue(scene.InputManager, new MouseState(0, 0, 0, ButtonState.Released,
                        ButtonState.Released, ButtonState.Pressed, ButtonState.Released, ButtonState.Released));
                    scene.PlayerHUD.Update(gameTime);
                    if (!messages.Any(message => message.Text.StartsWith("World time:")))
                        throw new Exception("Hotbar item use failed");
                    testedItem = true;
                }
                if (testedItem && !testedHand && !scene.IsPaused)
                {
                    var hand = (FirstPersonHand)typeof(GameScene).GetField("hand", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(scene);
                    var selected = typeof(PlayerHUD).GetField("selectedSlot", BindingFlags.NonPublic | BindingFlags.Instance);
                    int oldSlot = (int)selected.GetValue(scene.PlayerHUD);
                    var oldTargets = game.GraphicsDevice.GetRenderTargets();
                    using var target = new RenderTarget2D(game.GraphicsDevice, 320, 240, false, SurfaceFormat.Color, DepthFormat.Depth24);
                    int Pixels(int slot)
                    {
                        selected.SetValue(scene.PlayerHUD, slot);
                        game.GraphicsDevice.SetRenderTarget(target);
                        game.GraphicsDevice.Clear(Color.Black);
                        hand.Draw(gameTime);
                        var pixels = new Color[320 * 240];
                        target.GetData(pixels);
                        return pixels.Count(pixel => pixel.R > 0 || pixel.G > 0 || pixel.B > 0);
                    }
                    int empty = Array.FindIndex(scene.Inventory.Own.Slots, 0, 10, item => item == null);
                    int sword = Array.FindIndex(scene.Inventory.Own.Slots, 0, 10, item => item?.ItemId == "base:sword");
                    int bow = Array.FindIndex(scene.Inventory.Own.Slots, 0, 10, item => item?.ItemId == "base:bow");
                    if (empty < 0 || sword < 0 || bow < 0) throw new Exception("Missing hand or weapon slots");
                    int handPixels = Pixels(empty), swordPixels = Pixels(sword), bowPixels = Pixels(bow);
                    game.GraphicsDevice.SetRenderTargets(oldTargets);
                    selected.SetValue(scene.PlayerHUD, oldSlot);
                    if (handPixels < 20 || swordPixels <= handPixels || bowPixels <= handPixels)
                        throw new Exception($"First-person models not visible: {handPixels}, {swordPixels}, {bowPixels}");
                    testedHand = true;
                }
                if (testedHand && !testedArrow && !scene.IsPaused)
                {
                    var arrows = (ArrowEffects)typeof(GameScene).GetField("arrowEffects", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(scene);
                    var origin = scene.Camera.Position + new Vector3(0.5f, 0, -1);
                    var shot = new ArrowShotData { ShooterId = 1, OriginX = origin.X, OriginY = origin.Y, OriginZ = origin.Z, DirectionZ = -1 };
                    if (!arrows.Process(new NetworkPacket(CombatProtocol.ArrowEvent, shot.Serialize())))
                        throw new Exception("Arrow event was not handled");
                    arrows.Update(new GameTime(TimeSpan.FromSeconds(0.1), TimeSpan.FromSeconds(0.1)));
                    var oldTargets = game.GraphicsDevice.GetRenderTargets();
                    using var target = new RenderTarget2D(game.GraphicsDevice, 320, 240, false, SurfaceFormat.Color, DepthFormat.Depth24);
                    game.GraphicsDevice.SetRenderTarget(target);
                    game.GraphicsDevice.Clear(Color.Black);
                    arrows.Draw(gameTime);
                    var pixels = new Color[320 * 240];
                    target.GetData(pixels);
                    game.GraphicsDevice.SetRenderTargets(oldTargets);
                    if (!pixels.Any(pixel => pixel.R > 0 || pixel.G > 0 || pixel.B > 0))
                        throw new Exception("Arrow did not render");
                    testedArrow = true;
                }
                if (messages.Any(message => message.Text.EndsWith("čćžšđ")) && !sentWeather)
                {
                    Client.TrySend(new ModForge.Core.Network.NetworkPacket(ModForge.Core.Network.ChatProtocol.ClientMessage,
                        System.Text.Encoding.UTF8.GetBytes("/weather set rain")));
                    sentWeather = true;
                }
                if (testedItem && testedHand && testedArrow && sentWeather && scene.Weather.HasWeather && scene.Weather.Type == "rain" && ++readyFrames >= 5)
                {
                    if (!sleeperCreated)
                    {
                        if (!scene.SleepingPlayers.Process(new NetworkPacket(SleepingPlayerProtocol.State, new byte[8])) ||
                            !scene.SleepingPlayers.Process(new NetworkPacket(SleepingPlayerProtocol.Removal, new byte[1])))
                            throw new Exception("Malformed sleeping packets not handled");
                        if (combatTarget == null) combatTarget = CreatePlayer();
                        var remotePlayers = (Dictionary<int, RemotePlayer>)typeof(GameScene)
                            .GetField("players", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(scene);
                        if (remotePlayers.Count == 0) return;
                        while (combatTarget.GetStream().DataAvailable)
                        {
                            var packet = combatTarget.GetStream().HandlePacket();
                            if (packet?.Code == 4)
                            {
                                targetHealth = BitConverter.ToInt32(packet.Data, 0);
                                combatClock.Restart();
                            }
                        }
                        var selectedSlot = typeof(PlayerHUD).GetField("selectedSlot", BindingFlags.NonPublic | BindingFlags.Instance);
                        var combat = typeof(GameScene).GetMethod("HandleCombatInput", BindingFlags.NonPublic | BindingFlags.Instance);
                        if (combatStep == 0)
                        {
                            int empty = Array.FindIndex(scene.Inventory.Own.Slots, 0, 10, item => item == null);
                            selectedSlot.SetValue(scene.PlayerHUD, empty);
                            combat.Invoke(scene, new object[] { true, false });
                            combatClock.Restart();
                            combatStep = 1;
                        }
                        else if (combatStep == 1 && targetHealth == 16 && combatClock.Elapsed.TotalSeconds >= 0.6)
                        {
                            combat.Invoke(scene, new object[] { false, true });
                            combatClock.Restart();
                            combatStep = 2;
                        }
                        else if (combatStep == 2 && targetHealth == 20 && combatClock.Elapsed.TotalSeconds >= 0.6)
                        {
                            selectedSlot.SetValue(scene.PlayerHUD, Array.FindIndex(scene.Inventory.Own.Slots, 0, 10, item => item?.ItemId == "base:sword"));
                            combat.Invoke(scene, new object[] { true, false });
                            combatClock.Restart();
                            combatStep = 3;
                        }
                        else if (combatStep == 3 && targetHealth == 13 && combatClock.Elapsed.TotalSeconds >= 0.6)
                        {
                            selectedSlot.SetValue(scene.PlayerHUD, Array.FindIndex(scene.Inventory.Own.Slots, 0, 10, item => item?.ItemId == "base:bow"));
                            combat.Invoke(scene, new object[] { true, false });
                            combatClock.Restart();
                            combatStep = 4;
                        }
                        else if (combatStep == 4 && targetHealth == 7)
                        {
                            combatTarget.Close();
                            sleeperCreated = true;
                        }
                        return;
                    }
                    var sleepers = (Dictionary<int, RemotePlayer>)typeof(SleepingPlayerManager)
                        .GetField("sleepers", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(scene.SleepingPlayers);
                    if (!inspectRequested)
                    {
                        if (sleepers.Count == 0 || scene.IsPaused) return;
                        var handle = typeof(SleepingPlayerManager).GetMethod("HandleInput", BindingFlags.NonPublic | BindingFlags.Instance);
                        handle.Invoke(scene.SleepingPlayers, new object[] { new KeyboardState(), true });
                        handle.Invoke(scene.SleepingPlayers, new object[] { new KeyboardState(Keys.F), true });
                        var pending = (int?)typeof(InventoryController).GetField("pendingInspect", BindingFlags.NonPublic | BindingFlags.Instance)
                            .GetValue(scene.Inventory);
                        if (pending == null) return;
                        inspectRequested = true;
                        return;
                    }
                    if (!sleeperReconnected)
                    {
                        if (!scene.Inventory.IsOpen || ++sleeperFrames < 5) return;
                        var viewed = (InventoryState)typeof(InventoryController).GetField("viewed", BindingFlags.NonPublic | BindingFlags.Instance)
                            .GetValue(scene.Inventory);
                        if (!viewed.ReadOnly || viewed.Slots[0]?.ItemId != "base:survey")
                            throw new Exception("F did not open the sleeper's read-only inventory");
                        returningPlayer = CreatePlayer();
                        sleeperReconnected = true;
                        return;
                    }
                    if (scene.Inventory.IsOpen || sleepers.Count > 0) return;
                    returningPlayer.Close();
                    var controls = new SingleplayerSessionControls(game, session);
                    game.Components.Add(controls);
                    var oldPlayer = scene.Player;
                    typeof(SingleplayerSessionControls).GetMethod("ExitWorld", BindingFlags.NonPublic | BindingFlags.Instance)
                        .Invoke(controls, new object[] { null });
                    if (game.Scene is not SingleplayerScene || oldPlayer.Enabled)
                        throw new Exception("World exit did not disable the outgoing player");
                    oldPlayer.Physics.Update(0);
                    oldPlayer.NetworkSync.SendTransform(oldPlayer.Position, scene.Camera.Rotation);
                    if (oldPlayer.Physics.Scene != scene || oldPlayer.NetworkSync.Scene != scene)
                        throw new Exception("Player helpers lost their owning scene");
                    game.Components.Add(new ExitCheck(game));
                }
            }
        }
    }

    private static TcpClient CreatePlayer()
    {
        var local = (TcpClient)typeof(Client).GetField("client", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var connection = new TcpClient();
        connection.Connect((IPEndPoint)local.Client.RemoteEndPoint);
        var stream = connection.GetStream();
        stream.ReadTimeout = 5000;
        stream.SendPacket(new NetworkPacket(0, Encoding.UTF8.GetBytes("Sleeper")));
        while (true)
        {
            var packet = stream.HandlePacket() ?? throw new Exception("Sleeper login failed");
            if (packet.Code == 5) return connection;
        }
    }
}

sealed class ExitCheck(ModForge.Client.ModForge game) : GameComponent(game)
{
    private int frames;
    public override void Update(GameTime gameTime)
    {
        if (game.Scene is not SingleplayerScene) throw new Exception("World exit lost the menu scene");
        if (++frames >= 5) game.Exit();
    }
}
''')
            environment = os.environ.copy()
            environment.update(SDL_VIDEODRIVER="offscreen", SDL_AUDIODRIVER="dummy", XDG_CONFIG_HOME=str(config))
            build = subprocess.run(["dotnet", "build", str(project), "-v:q"], cwd=directory,
                                   env=environment, capture_output=True, text=True, timeout=90)
            self.assertEqual(build.returncode, 0, build.stdout + build.stderr)
            output = directory / "bin" / "Debug" / "net10.0"
            shutil.copytree(SERVER.parent, output / "LocalServer")
            client_mod = ROOT / "ModForge.Client" / "bin" / "Debug" / "net10.0" / "Mods" / "Base"
            shutil.copytree(client_mod, output / "Mods" / "Base")
            result = subprocess.run(["dotnet", str(output / "BundledCheck.dll"), str(save.parent)],
                                    cwd=directory, env=environment, capture_output=True, text=True, timeout=100)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertTrue((save / "data.db").exists())
            self.assertTrue((save / "world-time.json").exists())
            self.assertIn("Čarobnjak 42", json.loads((save / "operators.json").read_text()))
            with sqlite3.connect(save / "data.db") as database:
                self.assertIsNotNone(database.execute(
                    "SELECT 1 FROM Players WHERE Username = ?", ("Čarobnjak 42",)).fetchone())

    def test_owned_server_stops_and_can_restart(self):
        build_directory = ROOT / "ModForge.Client" / "bin" / "Debug" / "net10.0"
        with tempfile.TemporaryDirectory(dir=build_directory) as temporary:
            directory = Path(temporary)
            save = directory / "World"
            save.mkdir()
            (save / "ModForge.Server.World.BaseWorldGen.worldgen").touch()
            project = directory / "SessionCheck.csproj"
            project.write_text(
                '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                '<OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>'
                '</PropertyGroup><ItemGroup><ProjectReference Include="'
                + html.escape(str(CLIENT), quote=True) + '" /></ItemGroup></Project>'
            )
            (directory / "Program.cs").write_text('''
using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using ModForge.Client;

using var game = new ModForge.Client.ModForge();
for (int attempt = 0; attempt < 2; attempt++)
{
    var session = new SingleplayerSession(game);
    session.StartAsync(args[0]).GetAwaiter().GetResult();
    var field = typeof(SingleplayerSession).GetField("server", BindingFlags.NonPublic | BindingFlags.Instance);
    var server = (Process)field.GetValue(session);
    int id = server.Id;
    if (!Client.IsConnected) throw new Exception("Session is not connected");
    Client.Disconnect();
    try
    {
        using var process = Process.GetProcessById(id);
        if (!process.HasExited) throw new Exception("Owned server is still running");
    }
    catch (ArgumentException) { }
    session.Stop();
}
var crashed = new SingleplayerSession(game);
crashed.StartAsync(args[0]).GetAwaiter().GetResult();
var serverField = typeof(SingleplayerSession).GetField("server", BindingFlags.NonPublic | BindingFlags.Instance);
((Process)serverField.GetValue(crashed)).Kill();
var deadline = DateTime.UtcNow.AddSeconds(10);
while (Client.IsConnected && DateTime.UtcNow < deadline) Thread.Sleep(10);
if (Client.IsConnected) throw new Exception("Unexpected server exit was not detected");
crashed.Stop();
var cancelled = new SingleplayerSession(game);
var startup = cancelled.StartAsync(args[0]);
cancelled.Stop();
try { startup.GetAwaiter().GetResult(); }
catch (Exception) { }
if (Client.IsConnected || serverField.GetValue(cancelled) != null)
    throw new Exception("Cancelled startup left a connection or server behind");
''')
            environment = os.environ.copy()
            environment.update(SDL_VIDEODRIVER="offscreen", SDL_AUDIODRIVER="dummy", XDG_CONFIG_HOME=str(directory / "config"))
            result = subprocess.run(
                ["dotnet", "run", "--project", str(project), "--", str(save)],
                cwd=ROOT, env=environment, capture_output=True, text=True, timeout=90,
            )
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)

    def test_existing_save_and_client_reconnect(self):
        with tempfile.TemporaryDirectory() as temporary:
            directory = Path(temporary)
            save = directory / "World with spaces"
            save.mkdir()
            (save / "ModForge.Server.World.FlatWorldGen.worldgen").touch()
            (directory / "settings.json").write_text(json.dumps({"TicksPerSecond": 1}))
            with socket.socket() as reservation:
                for port in range(22000, 23000):
                    try:
                        reservation.bind(("127.0.0.1", port))
                        break
                    except OSError:
                        continue
                else:
                    self.fail("No test port available")
            server = subprocess.Popen(
                ["dotnet", str(SERVER), "--save", str(save), "--port", str(port)],
                cwd=directory, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                stderr=subprocess.PIPE, text=True,
            )
            try:
                deadline = time.monotonic() + 15
                while True:
                    try:
                        with socket.create_connection(("127.0.0.1", port), timeout=1):
                            break
                    except OSError:
                        if server.poll() is not None:
                            self.fail(f"Server exited: {server.stderr.read()}")
                        if time.monotonic() >= deadline:
                            self.fail("Server did not start")
                        time.sleep(0.05)

                project = directory / "Reconnect.csproj"
                project.write_text(
                    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                    '<OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>'
                    '</PropertyGroup><ItemGroup><ProjectReference Include="'
                    + html.escape(str(CLIENT), quote=True) + '" /></ItemGroup></Project>'
                )
                (directory / "Program.cs").write_text('''
using System;
using System.Threading;
using ModForge.Client;
using ModForge.Core.Network;

for (int attempt = 0; attempt < 2; attempt++)
{
    Client.Connect("127.0.0.1", short.Parse(args[0]), "Player");
    var deadline = DateTime.UtcNow.AddSeconds(10);
    bool received = false;
    while (DateTime.UtcNow < deadline && Client.IsConnected)
    {
        if (Client.TryReceive(out var packet) && packet.Code == 5) { received = true; break; }
        Thread.Sleep(10);
    }
    if (!received) throw new Exception("Initial state not received on connection " + attempt);
    if (attempt == 0)
    {
        for (int x = 0; x < 4; x++)
            if (!Client.TrySend(new NetworkPacket(1, new ChunkRequestData { X = x, Y = 0 }.Serialize())))
                throw new Exception("Failed to send chunk request");
        var chunks = new System.Collections.Generic.HashSet<int>();
        var chunkDeadline = DateTime.UtcNow.AddSeconds(10);
        while (chunks.Count < 4 && DateTime.UtcNow < chunkDeadline && Client.IsConnected)
        {
            if (Client.TryReceive(out var packet))
            {
                if (packet.Code == 1) chunks.Add(packet.AsType<ChunkData>().X);
            }
            else Thread.Sleep(10);
        }
        if (chunks.Count != 4) throw new Exception($"Only {chunks.Count} of 4 rapid chunk requests were received");
    }
    Client.Disconnect();
    if (Client.IsConnected || Client.TryReceive(out _)) throw new Exception("Connection was not cleared");
    Thread.Sleep(200);
}
''')
                result = subprocess.run(
                    ["dotnet", "run", "--project", str(project), "--", str(port)],
                    cwd=ROOT, capture_output=True, text=True, timeout=90,
                )
                diagnostics = result.stdout + result.stderr
                if server.poll() is not None:
                    diagnostics += "\nServer output:\n" + server.stdout.read() + server.stderr.read()
                self.assertEqual(result.returncode, 0, diagnostics)
                self.assertTrue((save / "data.db").exists())
            finally:
                if server.poll() is None:
                    server.stdin.write("/quit\n")
                    server.stdin.flush()
                    try:
                        server.wait(timeout=5)
                    except subprocess.TimeoutExpired:
                        server.kill()
                        server.wait()
                server.stdin.close()
                server.stdout.close()
                server.stderr.close()

    def test_missing_save_is_rejected(self):
        with tempfile.TemporaryDirectory() as temporary:
            result = subprocess.run(
                ["dotnet", str(SERVER), "--save", str(Path(temporary) / "missing"), "--port", "22123"],
                cwd=temporary, capture_output=True, text=True, timeout=15,
            )
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("Save must exist", result.stderr)


if __name__ == "__main__":
    unittest.main()