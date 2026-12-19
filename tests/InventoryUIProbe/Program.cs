using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Microsoft.Xna.Framework;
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
        void ExpectMove(byte from, byte to)
        {
            var packet = peer.GetStream().HandlePacket() ?? throw new Exception("Missing operation");
            if (packet.Code != InventoryProtocol.OperationCode || !packet.Data.SequenceEqual(new byte[] { InventoryProtocol.Swap, from, to }))
                throw new Exception("Incorrect operation");
        }
        Input([Keys.Tab], Point.Zero, ButtonState.Released);
        Input([], Point.Zero, ButtonState.Released);
        if (!inventory.IsOpen || !game.IsMouseVisible || game.LockMouse) throw new Exception("Inventory did not open");
        Click(0);
        if ((int?)selected.GetValue(inventory) != 0) throw new Exception("Item not picked up");
        inventory.Draw(time);
        Click(10);
        ExpectMove(0, 10);
        (slots[0], slots[10]) = (slots[10], slots[0]);
        State();
        Input([], At(10), ButtonState.Pressed);
        Input([], At(1), ButtonState.Released);
        ExpectMove(10, 1);
        (slots[10], slots[1]) = (slots[1], slots[10]);
        State();
        Click(10);
        Click(30);
        ExpectMove(10, 30);
        State(); // A rejected server operation leaves the authoritative slots unchanged.
        Click(1);
        slots[1] = new("test:changed", 1);
        State();
        if (selected.GetValue(inventory) != null) throw new Exception("Stale pickup was not cancelled");
        Click(1);
        Input([], Point.Zero, ButtonState.Pressed);
        Input([], Point.Zero, ButtonState.Released);
        if (selected.GetValue(inventory) != null || peer.Available != 0) throw new Exception("Outside click did not cancel pickup");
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
