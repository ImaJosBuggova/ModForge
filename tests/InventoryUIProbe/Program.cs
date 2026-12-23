using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Buffers.Binary;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client;
using ModForge.Client.GUI;
using ModForge.Client.Scenes;
using ModForge.Core;
using ModForge.Core.Network;

using var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
Client.Connect("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "Tester");
using var peer = listener.AcceptTcpClient();
peer.GetStream().ReadTimeout = 2000;
peer.GetStream().HandlePacket();
using var game = new ModForge.Client.ModForge();
game.Content.RootDirectory = Path.GetFullPath("ModForge.Client/bin/Debug/net10.0/Content");
game.Scene = new GameScene(game);
game.Components.Add(new CheckInventory(game, peer));
game.Run();
Client.Disconnect();

sealed class CheckInventory(ModForge.Client.ModForge game, TcpClient peer) : GameComponent(game)
{
    private int frames;
    public override void Update(GameTime time)
    {
        if (++frames < 3) return;
        var scene = (GameScene)game.Scene;
        var inventory = scene.Inventory;
        var type = typeof(InventoryController);
        var input = type.GetMethod("HandleInput", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var bounds = type.GetMethod("SlotBounds", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var selected = type.GetField("selected", BindingFlags.Instance | BindingFlags.NonPublic)!;
        typeof(GameScene).GetProperty("HasInitialState")!.SetValue(scene, true);
        var overlay = game.Components.OfType<DebugOverlay>().Single();
        if (overlay.DrawOrder <= scene.PlayerHUD.DrawOrder ||
            game.Components.OfType<ModForge.Client.World.TransparentChunkRenderer>().Any(renderer => renderer.DrawOrder >= overlay.DrawOrder))
            throw new Exception("Debug overlay must draw after terrain and world effects");
        var debugType = typeof(DebugOverlay);
        var debugInput = debugType.GetMethod("HandleKeyboard", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var visible = debugType.GetField("visible", BindingFlags.Instance | BindingFlags.NonPublic)!;
        void DebugKey(bool pressed, bool active = true) => debugInput.Invoke(overlay,
            [pressed ? new KeyboardState(Keys.F5) : new KeyboardState(), active]);
        bool IsDebugVisible() => (bool)visible.GetValue(overlay)!;
        DebugKey(true);
        if (!IsDebugVisible()) throw new Exception("F5 did not enable debug overlay");
        DebugKey(true);
        if (!IsDebugVisible()) throw new Exception("Holding F5 toggled the overlay twice");
        var oldPosition = scene.Player.Position;
        scene.Player.Position = new Vector3(-0.1f, 16, -16.1f);
        var requested = (HashSet<(int, int, int)>)typeof(GameScene).GetField("requestedChunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        var loaded = (HashSet<(int, int, int)>)typeof(GameScene).GetField("loadedChunks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene)!;
        requested.UnionWith([(0, 0, 0), (1, 0, 0), (2, 0, 0)]);
        loaded.UnionWith([(0, 0, 0), (1, 0, 0)]);
        string info = (string)debugType.GetMethod("DebugText", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, null)!;
        if (!info.Contains("Chunk: -1, 1, -2") || !info.Contains("Chunks ready/needed: 2/3") ||
            !info.Contains("Drawing chunks: 0") || !info.Contains("Updating chunks: 0") ||
            info.Contains("Active chunks:") || !info.Contains("VRAM: N/A") || !info.Contains("Ping: N/A"))
            throw new Exception($"Debug info does not report chunk position and progress correctly: {info}");
        debugType.GetField("videoMemory", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(overlay, (512 * 1024, 4096 * 1024));
        info = (string)debugType.GetMethod("DebugText", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, null)!;
        if (!info.Contains("VRAM: 512/4096 MiB (GPU-wide)"))
            throw new Exception($"GPU memory was not formatted correctly: {info}");
        requested.Clear();
        loaded.Clear();
        scene.Player.Position = oldPosition;
        using (var target = new RenderTarget2D(game.GraphicsDevice, 640, 360, false, SurfaceFormat.Color, DepthFormat.Depth24))
        {
            var oldTargets = game.GraphicsDevice.GetRenderTargets();
            game.GraphicsDevice.SetRenderTarget(target);
            game.GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Magenta, 0f, 0);
            game.GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            overlay.Draw(time);
            var pixels = new Color[640 * 360];
            target.GetData(pixels);
            if (pixels.Count(pixel => pixel != Color.Magenta) < 100)
                throw new Exception("Debug overlay did not render");
            game.GraphicsDevice.SetRenderTargets(oldTargets);
        }
        debugType.GetMethod("UpdatePing", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, [1d]);
        var pingRequest = peer.GetStream().HandlePacket() ?? throw new Exception("Missing ping request");
        if (pingRequest.Code != PingProtocol.Code || pingRequest.Data.Length != PingProtocol.PayloadSize)
            throw new Exception("Invalid ping request");
        var processPing = debugType.GetMethod("Process", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var wrongPing = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(wrongPing, BinaryPrimitives.ReadInt64LittleEndian(pingRequest.Data) + 1);
        processPing.Invoke(overlay, [new NetworkPacket(PingProtocol.Code, wrongPing)]);
        info = (string)debugType.GetMethod("DebugText", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, null)!;
        if (!info.Contains("Ping: N/A")) throw new Exception("Mismatched ping response accepted");
        processPing.Invoke(overlay, [pingRequest]);
        info = (string)debugType.GetMethod("DebugText", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, null)!;
        if (info.Contains("Ping: N/A") || !info.Contains(" ms")) throw new Exception("Ping not displayed");
        debugType.GetMethod("UpdatePing", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, [4d]);
        peer.GetStream().HandlePacket();
        debugType.GetMethod("UpdatePing", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, [10d]);
        info = (string)debugType.GetMethod("DebugText", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, null)!;
        if (!info.Contains("Ping: N/A")) throw new Exception("Timed out ping was not cleared");
        peer.GetStream().HandlePacket();
        debugType.GetField("frames", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(overlay, 120);
        debugType.GetField("updates", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(overlay, 80);
        peer.GetStream().SendPacket(new NetworkPacket(77, new byte[200]));
        if (!SpinWait.SpinUntil(() => Client.TrafficBytes.received >= 203, 5000))
            throw new Exception("Client did not count debug network traffic");
        var traffic = Client.TrafficBytes;
        debugType.GetField("lastReceived", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(overlay, 0L);
        debugType.GetField("lastSent", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(overlay, 0L);
        debugType.GetMethod("Sample", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, [2d]);
        if ((double)debugType.GetField("fps", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(overlay)! != 60 ||
            (double)debugType.GetField("ups", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(overlay)! != 40)
            throw new Exception("FPS or UPS calculation is incorrect");
        if ((double)debugType.GetField("download", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(overlay)! != traffic.received / 2d ||
            (double)debugType.GetField("upload", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(overlay)! != traffic.sent / 2d)
            throw new Exception("Download or upload rate calculation is incorrect");
        DebugKey(false);
        DebugKey(true, false);
        if (!IsDebugVisible()) throw new Exception("Inactive window toggled debug overlay");
        DebugKey(false);
        DebugKey(true);
        if (IsDebugVisible()) throw new Exception("F5 did not disable debug overlay");
        DebugKey(false);
        var slots = new InventorySlot[InventoryProtocol.SlotCount];
        slots[0] = new("test:a", 5);
        slots[1] = new("test:b", 1);
        void State(bool readOnly = false) => inventory.Process(new NetworkPacket(InventoryProtocol.StateCode,
            InventoryProtocol.Serialize(new InventoryState(1, readOnly, slots))));
        State();
        void Input(Keys[] keys, Point point, ButtonState button) =>
            input.Invoke(inventory, [new KeyboardState(keys), new MouseState(point.X, point.Y, 0, button,
                ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released), true]);
        Point At(int slot) => ((Rectangle)bounds.Invoke(inventory, [slot])!).Center;
        void Click(int slot)
        {
            Input([], At(slot), ButtonState.Pressed);
            Input([], At(slot), ButtonState.Released);
        }
        int ExpectMove(byte from, byte to)
        {
            var packet = peer.GetStream().HandlePacket() ?? throw new Exception("Missing operation");
            if (packet.Code != InventoryProtocol.PredictedOperationCode ||
                !InventoryProtocol.TryReadPredictedSwap(packet.Data, out int id, out byte source, out byte destination, out _) ||
                source != from || destination != to)
                throw new Exception("Incorrect operation");
            return id;
        }
        void Ack(int id) => inventory.Process(new NetworkPacket(InventoryProtocol.PredictedOperationCode,
            InventoryProtocol.PredictedResult(id, new InventoryState(1, false, (InventorySlot[])slots.Clone()))));
        Input([Keys.Tab], Point.Zero, ButtonState.Released);
        Input([], Point.Zero, ButtonState.Released);
        if (!inventory.IsOpen || !game.IsMouseVisible || game.LockMouse) throw new Exception("Inventory did not open");
        DebugKey(true);
        if (IsDebugVisible()) throw new Exception("F5 toggled debug overlay in inventory");
        DebugKey(false);
        Click(0);
        if ((int?)selected.GetValue(inventory) != 0) throw new Exception("Item not picked up");
        inventory.Draw(time);
        Click(10);
        int first = ExpectMove(0, 10);
        if (inventory.Own.Slots[0] != null || inventory.Own.Slots[10]?.ItemId != "test:a")
            throw new Exception("Move did not update inventory immediately");
        Click(10);
        Click(1);
        int second = ExpectMove(10, 1);
        if (inventory.Own.Slots[1]?.ItemId != "test:a" || inventory.Own.Slots[10]?.ItemId != "test:b")
            throw new Exception("Second move did not predict immediately");
        slots[2] = new("test:external", 1);
        State();
        if (inventory.Own.Slots[1]?.ItemId != "test:a" || inventory.Own.Slots[2]?.ItemId != "test:external")
            throw new Exception("Unsolicited update did not reapply pending moves");
        (slots[0], slots[10]) = (slots[10], slots[0]);
        Ack(first);
        if (inventory.Own.Slots[1]?.ItemId != "test:a" || inventory.Own.Slots[10]?.ItemId != "test:b")
            throw new Exception("First acknowledgement lost the later predicted move");
        (slots[10], slots[1]) = (slots[1], slots[10]);
        Ack(second);
        Input([], At(10), ButtonState.Pressed);
        Input([], At(1), ButtonState.Released);
        int third = ExpectMove(10, 1);
        (slots[10], slots[1]) = (slots[1], slots[10]);
        Ack(third);
        Click(10);
        Click(30);
        int rejected = ExpectMove(10, 30);
        if (inventory.Own.Slots[30]?.ItemId != "test:a")
            throw new Exception("Equipment move was not predicted");
        Click(1);
        Click(11);
        int afterRejected = ExpectMove(1, 11);
        Ack(rejected);
        if (inventory.Own.Slots[30] != null || inventory.Own.Slots[10]?.ItemId != "test:a" ||
            inventory.Own.Slots[11]?.ItemId != "test:b")
            throw new Exception("Rejected move was not corrected while retaining the later move");
        (slots[1], slots[11]) = (slots[11], slots[1]);
        Ack(afterRejected);
        (slots[1], slots[11]) = (slots[11], slots[1]);
        State();
        Click(10);
        Click(30);
        int rejectedChain = ExpectMove(10, 30);
        Click(30);
        Click(12);
        int dependent = ExpectMove(30, 12);
        Ack(rejectedChain);
        if (inventory.Own.Slots[10]?.ItemId != "test:a" || inventory.Own.Slots[12] != null)
            throw new Exception("A dependent move was replayed against the wrong items after rejection");
        Ack(dependent);
        Click(10);
        Click(12);
        int delayed = ExpectMove(10, 12);
        inventory.Process(new NetworkPacket(InventoryProtocol.PredictedOperationCode, [1, 2, 3]));
        if (inventory.Own.Slots[12]?.ItemId != "test:a")
            throw new Exception("Invalid response changed a pending prediction");
        inventory.Update(new GameTime(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10)));
        if (inventory.Own.Slots[10]?.ItemId != "test:a" || inventory.Own.Slots[12] != null)
            throw new Exception("Unconfirmed move was not rolled back after timeout");
        Click(10);
        Click(11);
        if (peer.Available != 0) throw new Exception("Inventory accepted moves while awaiting a timed-out response");
        (slots[10], slots[12]) = (slots[12], slots[10]);
        Ack(delayed);
        if (inventory.Own.Slots[12]?.ItemId != "test:a")
            throw new Exception("Late acknowledgement did not restore the authoritative inventory");
        Click(1);
        slots[1] = new("test:changed", 1);
        State();
        if (selected.GetValue(inventory) != null) throw new Exception("Stale pickup was not cancelled");
        Click(1);
        Input([], Point.Zero, ButtonState.Pressed);
        Input([], Point.Zero, ButtonState.Released);
        if (selected.GetValue(inventory) != null || peer.Available != 0) throw new Exception("Outside click did not cancel pickup");
        slots[6] = new("test:stack", 5);
        slots[7] = null;
        State();
        void RightClick(int slot)
        {
            var point = At(slot);
            input.Invoke(inventory, [new KeyboardState(), new MouseState(point.X, point.Y, 0,
                ButtonState.Released, ButtonState.Released, ButtonState.Pressed, ButtonState.Released, ButtonState.Released), true]);
            Input([], point, ButtonState.Released);
        }
        int ExpectTransfer(byte from, byte to, int count)
        {
            var packet = peer.GetStream().HandlePacket() ?? throw new Exception("Missing transfer");
            if (packet.Code != InventoryProtocol.PredictedOperationCode ||
                !InventoryProtocol.TryReadPredictedTransfer(packet.Data, out int id, out byte actualFrom,
                    out byte actualTo, out int actualCount, out _) ||
                from != actualFrom || to != actualTo || count != actualCount)
                throw new Exception("Incorrect transfer");
            return id;
        }
        RightClick(6);
        if ((int)type.GetField("selectedCount", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(inventory)! != 3)
            throw new Exception("Right click did not pick up half, rounded up");
        RightClick(7);
        int one = ExpectTransfer(6, 7, 1);
        if (inventory.Own.Slots[6]?.Count != 4 || inventory.Own.Slots[7]?.Count != 1)
            throw new Exception("Right click did not predict one-item placement");
        slots[6] = slots[6] with { Count = 4 };
        slots[7] = new("test:stack", 1);
        Ack(one);
        Click(7);
        int rest = ExpectTransfer(6, 7, 2);
        slots[6] = slots[6] with { Count = 2 };
        slots[7] = slots[7] with { Count = 3 };
        Ack(rest);
        Input([], At(7), ButtonState.Pressed);
        Input([], Point.Zero, ButtonState.Released);
        int drop = ExpectTransfer(7, InventoryProtocol.Outside, 3);
        if (inventory.Own.Slots[7] != null) throw new Exception("Dragged drop was not predicted");
        slots[7] = null;
        Ack(drop);
        var catalog = new[]
        {
            new RecipeDefinition("test:recipe", "test:output", 1, 1000, [new RecipeIngredient("test:changed", 1)]),
            new RecipeDefinition("test:missing", "test:missing", 1, 1000, [new RecipeIngredient("test:none", 1)])
        };
        inventory.Process(new NetworkPacket(CraftingProtocol.CatalogCode, CraftingProtocol.Serialize(catalog)));
        var tabsBounds = (Rectangle)type.GetProperty("TabsBounds", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(inventory)!;
        var craftingTab = new Point(tabsBounds.X + tabsBounds.Width * 3 / 4, tabsBounds.Center.Y);
        Input([], craftingTab, ButtonState.Pressed);
        Input([], craftingTab, ButtonState.Released);
        var available = (RecipeDefinition[])type.GetMethod("AvailableRecipes", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(inventory, null)!;
        if (available.Length != 1 || available[0].Id != "test:recipe") throw new Exception("Incorrect craftable recipes");
        var full = Enumerable.Repeat<InventorySlot>(new("test:full", InventoryProtocol.MaxStack), InventoryProtocol.SlotCount).ToArray();
        full[0] = new("test:changed", 2);
        if (CraftingProtocol.HasOutputSpace(catalog[0], full)) throw new Exception("Full inventory accepted crafting output");
        full[0] = new("test:changed", 1);
        if (!CraftingProtocol.HasOutputSpace(catalog[0], full)) throw new Exception("Consumed slot should fit crafting output");
        inventory.Draw(time);
        var craft = ((Rectangle)type.GetMethod("CraftButtonBounds", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(inventory, [0])!).Center;
        Input([], craft, ButtonState.Pressed);
        Input([], craft, ButtonState.Released);
        var craftPacket = peer.GetStream().HandlePacket() ?? throw new Exception("Missing crafting request");
        if (craftPacket.Code != CraftingProtocol.RequestCode ||
            !CraftingProtocol.TryDeserialize<string>(craftPacket.Data, out var recipeId) || recipeId != "test:recipe")
            throw new Exception("Incorrect crafting request");
        Input([], craft, ButtonState.Pressed);
        Input([], craft, ButtonState.Released);
        if (peer.Available != 0) throw new Exception("Duplicate crafting request");
        inventory.Process(new NetworkPacket(CraftingProtocol.StatusCode, CraftingProtocol.Serialize(new CraftingStatus("Done", 0))));
        type.GetMethod("Open", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(inventory, [new InventoryState(2, true, slots)]);
        Click(1);
        Click(30);
        if (selected.GetValue(inventory) != null || peer.Available != 0) throw new Exception("Read-only inventory accepted input");
        inventory.Draw(time);
        inventory.Close();
        if (inventory.IsOpen || !game.LockMouse) throw new Exception("Inventory did not close");
        typeof(GameScene).GetProperty("HasInitialState")!.SetValue(scene, false);
        Console.WriteLine("inventory UI probe passed");
        game.Exit();
    }
}
