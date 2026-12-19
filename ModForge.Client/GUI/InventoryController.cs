using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Items;
using ModForge.Client.Scenes;
using ModForge.Core.Network;

namespace ModForge.Client.GUI;

public sealed class InventoryController : GameObject
{
    private readonly GameScene scene;
    private SpriteBatch batch;
    private SpriteFont font;
    private KeyboardState previousKeyboard;
    private MouseState previousMouse;
    private InventoryState own;
    private InventoryState viewed;
    private int? pendingInspect;
    private int? selected;
    private bool pendingSwap;
    private bool suppressInput;

    public bool IsOpen { get; private set; }
    public bool BlocksGameplay => IsOpen || suppressInput;
    public InventoryState Own => own;

    public InventoryController(GameScene scene) : base(scene)
    {
        this.scene = scene;
        UpdateOrder = -16;
        DrawOrder = 50;
    }

    protected override void LoadContent()
    {
        batch = new SpriteBatch(GraphicsDevice);
        font = Game.Content.Load<SpriteFont>("Orbitron");
        previousKeyboard = Keyboard.GetState();
        previousMouse = Mouse.GetState();
    }

    public bool Process(NetworkPacket packet)
    {
        if (packet.Code != InventoryProtocol.StateCode) return false;
        if (!InventoryProtocol.TryDeserialize(packet.Data, out var state)) return true;
        if (!state.ReadOnly)
        {
            own = state;
            pendingSwap = false;
            if (IsOpen && viewed?.ReadOnly != true) viewed = own;
        }
        else if (pendingInspect == state.PlayerId && !scene.IsMenuOpen && scene.Chat?.BlocksGameplay != true &&
                 scene.HasInitialState && !scene.Player.IsDead)
        {
            pendingInspect = null;
            Open(state);
        }
        return true;
    }

    public bool RequestInspect(int playerId)
    {
        if (playerId <= 0 || !scene.HasInitialState || scene.Player.IsDead || scene.IsMenuOpen ||
            scene.Chat?.BlocksGameplay == true || IsOpen) return false;
        if (!Client.TrySend(new NetworkPacket(InventoryProtocol.InspectCode, InventoryProtocol.InspectRequest(playerId)))) return false;
        pendingInspect = playerId;
        return true;
    }

    public Item ItemAt(int slot)
    {
        if (own == null || slot < 0 || slot >= own.Slots.Length || own.Slots[slot] is not { } entry) return null;
        return ModLoader.TryGetItem(entry.ItemId, out var item) ? item : null;
    }

    public override void Update(GameTime gameTime)
    {
        suppressInput = false;
        HandleInput(Keyboard.GetState(), Mouse.GetState(), Game.IsActive);
    }

    internal void HandleInput(KeyboardState keyboard, MouseState mouse, bool active)
    {
        if (active)
        {
            bool tab = keyboard.IsKeyDown(Keys.Tab) && previousKeyboard.IsKeyUp(Keys.Tab);
            bool escape = keyboard.IsKeyDown(Keys.Escape) && previousKeyboard.IsKeyUp(Keys.Escape);
            bool pressed = mouse.LeftButton == ButtonState.Pressed && previousMouse.LeftButton == ButtonState.Released;
            if (IsOpen && (scene.Player.IsDead || scene.IsMenuOpen || tab || escape)) Close();
            else if (!IsOpen && scene.HasInitialState && !scene.Player.IsDead && !scene.IsMenuOpen && scene.Chat?.BlocksGameplay != true)
            {
                if (tab && own != null) Open(own);
            }
            else if (IsOpen && pressed && viewed?.ReadOnly == false && !pendingSwap)
            {
                int slot = SlotAt(mouse.Position);
                if (slot >= 0)
                {
                    if (selected is int source)
                    {
                        if (source != slot)
                            pendingSwap = Client.TrySend(new NetworkPacket(InventoryProtocol.OperationCode,
                                [InventoryProtocol.Swap, (byte)source, (byte)slot]));
                        selected = null;
                    }
                    else if (viewed.Slots[slot] != null) selected = slot;
                }
                else selected = null;
            }
        }
        previousKeyboard = keyboard;
        previousMouse = mouse;
    }

    public void SleeperRemoved(int playerId)
    {
        if (pendingInspect == playerId) pendingInspect = null;
        if (IsOpen && viewed?.ReadOnly == true && viewed.PlayerId == playerId) Close();
    }

    private void Open(InventoryState state)
    {
        viewed = state;
        selected = null;
        pendingInspect = null;
        IsOpen = true;
        Game.IsMouseVisible = true;
        Game.LockMouse = false;
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        viewed = null;
        selected = null;
        pendingInspect = null;
        suppressInput = true;
        Game.IsMouseVisible = scene.Player.IsDead || scene.IsMenuOpen;
        Game.LockMouse = !Game.IsMouseVisible;
        if (Game.LockMouse) Mouse.SetPosition(Game.Window.ClientBounds.Width / 2, Game.Window.ClientBounds.Height / 2);
    }

    private int SlotSize => Math.Max(1, Math.Min(58, Math.Min((GraphicsDevice.Viewport.Width - 48) / 10 - 4,
        (GraphicsDevice.Viewport.Height - 110) / 3 - 4)));

    private Rectangle SlotBounds(int slot)
    {
        int size = SlotSize;
        int width = 10 * (size + 4) - 4;
        int height = 3 * (size + 4) - 4;
        return new Rectangle((GraphicsDevice.Viewport.Width - width) / 2 + slot % 10 * (size + 4),
            (GraphicsDevice.Viewport.Height - height) / 2 + slot / 10 * (size + 4), size, size);
    }

    private int SlotAt(Point point)
    {
        for (int slot = 0; slot < InventoryProtocol.SlotCount; slot++)
            if (SlotBounds(slot).Contains(point)) return slot;
        return -1;
    }

    public override void Draw(GameTime gameTime)
    {
        if (!IsOpen || viewed == null) return;
        var texture = Utils.BlankTexture(GraphicsDevice);
        batch.Begin();
        batch.Draw(texture, GraphicsDevice.Viewport.Bounds, Color.Black * 0.72f);
        var first = SlotBounds(0);
        DrawFitted(viewed.ReadOnly ? "Sleeper inventory" : "Inventory", new Vector2(first.X, Math.Max(4, first.Y - 38)),
            Math.Max(1, GraphicsDevice.Viewport.Width - 2 * first.X), Color.White);
        int hovered = SlotAt(Mouse.GetState().Position);
        for (int slot = 0; slot < InventoryProtocol.SlotCount; slot++)
        {
            var bounds = SlotBounds(slot);
            batch.Draw(texture, bounds, slot == selected ? Color.Gold : slot == hovered ? Color.Gray : Color.DimGray);
            if (viewed.Slots[slot] is not { } entry) continue;
            var inner = new Rectangle(bounds.X + 3, bounds.Y + 3, Math.Max(1, bounds.Width - 6), Math.Max(1, bounds.Height - 6));
            bool found = ModLoader.TryGetItem(entry.ItemId, out var item);
            var iconTexture = found ? scene.ItemRenderer.GetIcon(item) : null;
            if (iconTexture != null) batch.Draw(iconTexture, inner, Color.White);
            else
            {
                batch.Draw(texture, inner, found ? item.Color : Color.DarkSlateGray);
                DrawFitted(found ? item.Icon : "?", new Vector2(bounds.X + 5, bounds.Y + 5), Math.Max(1, bounds.Width - 10), Color.White);
            }
            if (entry.Count > 1)
                DrawFitted(entry.Count.ToString(), new Vector2(bounds.X + 5, bounds.Bottom - Math.Min(20, bounds.Height)),
                    Math.Max(1, bounds.Width - 10), Color.White);
        }
        if (hovered >= 0 && viewed.Slots[hovered] is { } hoveredItem)
        {
            string name = ModLoader.TryGetItem(hoveredItem.ItemId, out var definition) ? definition.Name : hoveredItem.ItemId;
            var bottom = SlotBounds(20).Bottom;
            DrawFitted(name, new Vector2(first.X, Math.Min(GraphicsDevice.Viewport.Height - 22, bottom + 12)),
                Math.Max(1, GraphicsDevice.Viewport.Width - 2 * first.X), Color.White);
        }
        batch.End();
    }

    private void DrawFitted(string text, Vector2 position, float width, Color color)
    {
        var safe = new string(Array.ConvertAll(text.ToCharArray(), character => font.Characters.Contains(character) ? character : '?'));
        float scale = Math.Min(1, width / Math.Max(1, font.MeasureString(safe).X));
        batch.DrawString(font, safe, position, color, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) batch?.Dispose();
        base.Dispose(disposing);
    }
}