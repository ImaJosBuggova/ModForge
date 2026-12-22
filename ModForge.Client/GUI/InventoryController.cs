using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Items;
using ModForge.Client.Scenes;
using ModForge.Core.Network;

namespace ModForge.Client.GUI;

public sealed class InventoryController : GUIElement
{
    private readonly GameScene scene;
    private SpriteBatch batch;
    private SpriteFont font;
    private KeyboardState previousKeyboard;
    private MouseState previousMouse;
    private InventoryState own;
    private InventoryState confirmed;
    private readonly Queue<(int id, int source, int destination, InventorySlot sourceItem, InventorySlot destinationItem, int count)> pendingMoves = new();
    private int nextMoveId = 1;
    private double pendingAge;
    private bool predictionSuspended;
    private InventoryState viewed;
    private int? pendingInspect;
    private int? selected;
    private InventorySlot selectedItem;
    private int selectedCount;
    private int? pressedSlot;
    private bool suppressInput;
    private readonly Item[] slotItems = new Item[InventoryProtocol.SlotCount];
    private readonly Texture2D[] slotIcons = new Texture2D[InventoryProtocol.SlotCount];
    private TabControl tabs;
    private RecipeDefinition[] recipes = [];
    private int firstRecipe;
    private bool awaitingCraft;
    private double craftingRemaining;
    private string craftingMessage;

    public bool IsOpen { get; private set; }
    public bool BlocksGameplay => IsOpen || suppressInput;
    public InventoryState Own => own;

    public InventoryController(GameScene scene) : base(scene)
    {
        this.scene = scene;
        UpdateOrder = -16;
        DrawOrder = 50;
        BorderRadius = 6;
    }

    protected override void LoadContent()
    {
        batch = new SpriteBatch(GraphicsDevice);
        font = Game.Content.Load<SpriteFont>("Orbitron");
        tabs = new TabControl(this) { BorderColor = new Color(31, 35, 40), BorderThickness = 1, BorderRadius = 4 };
        tabs.AddTab("Inventory");
        tabs.AddTab("Crafting");
        previousKeyboard = Keyboard.GetState();
        previousMouse = Mouse.GetState();
    }

    public bool Process(NetworkPacket packet)
    {
        if (packet.Code == CraftingProtocol.CatalogCode)
        {
            if (CraftingProtocol.TryDeserialize<RecipeDefinition[]>(packet.Data, out var catalog) &&
                catalog.All(CraftingProtocol.IsValid) &&
                catalog.Select(recipe => recipe.Id).Distinct(StringComparer.Ordinal).Count() == catalog.Length)
                recipes = catalog;
            else
                Console.WriteLine("Invalid crafting recipe catalog received.");
            return true;
        }
        if (packet.Code == CraftingProtocol.StatusCode)
        {
            if (CraftingProtocol.TryDeserialize<CraftingStatus>(packet.Data, out var status) &&
                status.Message != null && status.DurationMs >= 0 && status.DurationMs <= CraftingProtocol.MaxDurationMs)
            {
                craftingMessage = status.Message;
                craftingRemaining = status.DurationMs / 1000.0;
                awaitingCraft = status.DurationMs > 0;
            }
            else Console.WriteLine("Invalid crafting status received.");
            return true;
        }
        if (packet.Code == InventoryProtocol.PredictedOperationCode)
        {
            if (!InventoryProtocol.TryReadPredictedResult(packet.Data, out int requestId, out var result) ||
                pendingMoves.Count == 0 || pendingMoves.Peek().id != requestId ||
                confirmed == null || result.PlayerId != confirmed.PlayerId)
            {
                Console.WriteLine("Invalid inventory operation response.");
                return true;
            }
            pendingMoves.Dequeue();
            pendingAge = 0;
            if (pendingMoves.Count == 0) predictionSuspended = false;
            ApplyState(result);
            return true;
        }
        if (packet.Code != InventoryProtocol.StateCode) return false;
        if (!InventoryProtocol.TryDeserialize(packet.Data, out var state))
        {
            Console.WriteLine("Invalid inventory state received.");
            return true;
        }
        if (!state.ReadOnly)
        {
            if (confirmed != null && state.PlayerId != confirmed.PlayerId)
            {
                Console.WriteLine("Inventory state belongs to another player.");
                return true;
            }
            ApplyState(state);
        }
        else if (pendingInspect == state.PlayerId && !scene.IsMenuOpen && scene.Chat?.BlocksGameplay != true &&
                 scene.HasInitialState && !scene.Player.IsDead)
        {
            pendingInspect = null;
            Open(state);
        }
        return true;
    }

    private void ApplyState(InventoryState state)
    {
        confirmed = state;
        var slots = (InventorySlot[])state.Slots.Clone();
        if (!predictionSuspended)
            foreach (var (_, source, destination, sourceItem, destinationItem, count) in pendingMoves)
                if (slots[source] == sourceItem &&
                    (destination == InventoryProtocol.Outside || slots[destination] == destinationItem))
                {
                    if (count == 0) (slots[source], slots[destination]) = (slots[destination], slots[source]);
                    else InventoryProtocol.ApplyTransfer(slots, source, destination, count);
                }
        own = state with { Slots = slots };
        if (selected is int selectedSlot && own.Slots[selectedSlot] != selectedItem)
        {
            selected = null;
            selectedItem = null;
            pressedSlot = null;
        }
        if (IsOpen && viewed?.ReadOnly != true) viewed = own;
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
        craftingRemaining = Math.Max(0, craftingRemaining - gameTime.ElapsedGameTime.TotalSeconds);
        if (pendingMoves.Count > 0 && !predictionSuspended)
        {
            pendingAge += gameTime.ElapsedGameTime.TotalSeconds;
            if (!Client.IsConnected || pendingAge >= 10)
            {
                predictionSuspended = true;
                Console.WriteLine("Inventory prediction timed out or disconnected; waiting for server confirmation.");
                ApplyState(confirmed);
            }
        }
        HandleInput(Keyboard.GetState(), Mouse.GetState(), Game.IsActive);
    }

    internal void HandleInput(KeyboardState keyboard, MouseState mouse, bool active)
    {
        if (scene.IsLoading)
        {
            previousKeyboard = keyboard;
            previousMouse = mouse;
            return;
        }
        if (active)
        {
            bool tab = keyboard.IsKeyDown(Keys.Tab) && previousKeyboard.IsKeyUp(Keys.Tab);
            bool escape = keyboard.IsKeyDown(Keys.Escape) && previousKeyboard.IsKeyUp(Keys.Escape);
            bool pressed = mouse.LeftButton == ButtonState.Pressed && previousMouse.LeftButton == ButtonState.Released;
            bool released = mouse.LeftButton == ButtonState.Released && previousMouse.LeftButton == ButtonState.Pressed;
            bool rightPressed = mouse.RightButton == ButtonState.Pressed && previousMouse.RightButton == ButtonState.Released;
            if (IsOpen && (scene.Player.IsDead || scene.IsMenuOpen || tab || escape)) Close();
            else if (!IsOpen && scene.HasInitialState && !scene.Player.IsDead && !scene.IsMenuOpen && scene.Chat?.BlocksGameplay != true)
            {
                if (tab && own != null) Open(own);
            }
            else if (IsOpen && !viewed.ReadOnly && pressed && TabsBounds.Contains(mouse.Position))
            {
                tabs.Bounds = TabsBounds;
                if (tabs.HandleInput(mouse.Position, true))
                {
                    selected = null;
                    selectedItem = null;
                    pressedSlot = null;
                }
            }
            else if (IsOpen && !viewed.ReadOnly && tabs.SelectedIndex == 1)
            {
                var available = AvailableRecipes();
                int visible = VisibleRecipes;
                if (CraftListBounds.Contains(mouse.Position))
                {
                    int delta = mouse.ScrollWheelValue - previousMouse.ScrollWheelValue;
                    if (delta != 0)
                        firstRecipe = Math.Clamp(firstRecipe - Math.Sign(delta), 0, Math.Max(0, available.Length - visible));
                    if (pressed && !awaitingCraft)
                    {
                        int index = firstRecipe + (mouse.Y - CraftListBounds.Y) / 48;
                        if (index >= firstRecipe && index < available.Length && index < firstRecipe + visible &&
                            CraftButtonBounds(index - firstRecipe).Contains(mouse.Position))
                        {
                            awaitingCraft = Client.TrySend(new NetworkPacket(CraftingProtocol.RequestCode,
                                CraftingProtocol.Serialize(available[index].Id)));
                            craftingMessage = awaitingCraft ? "Requesting craft..." : "Could not send crafting request.";
                        }
                    }
                }
            }
            else if (IsOpen && rightPressed && viewed?.ReadOnly == false && !predictionSuspended)
            {
                int slot = SlotAt(mouse.Position);
                if (slot >= 0 && selected is int from && slot != from)
                    Transfer(from, slot, 1);
                else if (selected is int source && slot == source)
                {
                    if (--selectedCount == 0) { selected = null; selectedItem = null; }
                }
                else if (selected is int dropped && slot < 0 && !InventoryBounds.Contains(mouse.Position))
                    Transfer(dropped, InventoryProtocol.Outside, 1);
                else if (slot >= 0 && selected == null && viewed.Slots[slot] is { } item)
                {
                    selected = slot;
                    selectedItem = item;
                    selectedCount = (item.Count + 1) / 2;
                }
            }
            else if (IsOpen && pressed && viewed?.ReadOnly == false && !predictionSuspended)
            {
                int slot = SlotAt(mouse.Position);
                pressedSlot = slot >= 0 ? slot : null;
                if (slot >= 0)
                {
                    if (selected is int source)
                    {
                        if (source != slot)
                        {
                            if (selectedCount == selectedItem.Count &&
                                (viewed.Slots[slot] == null || viewed.Slots[slot].ItemId != selectedItem.ItemId))
                                Move(source, slot);
                            else Transfer(source, slot, Math.Min(selectedCount,
                                InventoryProtocol.MaxStack - (viewed.Slots[slot]?.Count ?? 0)));
                        }
                        else { selected = null; selectedItem = null; }
                    }
                    else if (viewed.Slots[slot] is { } item) { selected = slot; selectedItem = item; selectedCount = item.Count; }
                }
                else { selected = null; selectedItem = null; }
            }
            else if (IsOpen && released && selected is int source && pressedSlot == source && !predictionSuspended)
            {
                int destination = SlotAt(mouse.Position);
                if (destination >= 0 && destination != source)
                {
                    if (selectedCount == selectedItem.Count &&
                        (viewed.Slots[destination] == null || viewed.Slots[destination].ItemId != selectedItem.ItemId))
                        Move(source, destination);
                    else Transfer(source, destination, Math.Min(selectedCount,
                        InventoryProtocol.MaxStack - (viewed.Slots[destination]?.Count ?? 0)));
                }
                else if (destination < 0 && !InventoryBounds.Contains(mouse.Position))
                    Transfer(source, InventoryProtocol.Outside, selectedCount);
                pressedSlot = null;
            }
        }
        previousKeyboard = keyboard;
        previousMouse = mouse;
    }

    private void Move(int source, int destination)
    {
        if (pendingMoves.Count >= 128)
        {
            Console.WriteLine("Too many pending inventory operations; waiting for the server.");
        }
        else
        {
            int id = nextMoveId;
            nextMoveId = id == int.MaxValue ? 1 : id + 1;
            if (Client.TrySend(new NetworkPacket(InventoryProtocol.PredictedOperationCode,
                InventoryProtocol.PredictedSwap(id, (byte)source, (byte)destination, own))))
            {
                pendingMoves.Enqueue((id, source, destination, own.Slots[source], own.Slots[destination], 0));
                ApplyState(confirmed);
            }
            else Console.WriteLine("Could not send inventory operation.");
        }
        selected = null;
        selectedItem = null;
        pressedSlot = null;
    }

    private void Transfer(int source, int destination, int count)
    {
        if (count <= 0 || count > selectedCount || pendingMoves.Count >= 128) return;
        var sourceItem = own.Slots[source];
        var destinationItem = destination == InventoryProtocol.Outside ? null : own.Slots[destination];
        var preview = (InventorySlot[])own.Slots.Clone();
        if (!InventoryProtocol.ApplyTransfer(preview, source, destination, count)) return;
        int id = nextMoveId;
        nextMoveId = id == int.MaxValue ? 1 : id + 1;
        if (!Client.TrySend(new NetworkPacket(InventoryProtocol.PredictedOperationCode,
            InventoryProtocol.PredictedTransfer(id, (byte)source, (byte)destination, count, own))))
        {
            Console.Error.WriteLine("Could not send inventory transfer.");
            return;
        }
        pendingMoves.Enqueue((id, source, destination, sourceItem, destinationItem, count));
        int remaining = selectedCount - count;
        selected = null;
        selectedItem = null;
        pressedSlot = null;
        ApplyState(confirmed);
        if (remaining > 0 && own.Slots[source] is { } updated)
        {
            selected = source;
            selectedItem = updated;
            selectedCount = remaining;
        }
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
        selectedItem = null;
        pressedSlot = null;
        pendingInspect = null;
        IsOpen = true;
        tabs.Select(0);
        firstRecipe = 0;
        Game.IsMouseVisible = true;
        Game.LockMouse = false;
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        viewed = null;
        selected = null;
        selectedItem = null;
        pressedSlot = null;
        pendingInspect = null;
        suppressInput = true;
        Game.IsMouseVisible = scene.Player.IsDead || scene.IsMenuOpen;
        Game.LockMouse = !Game.IsMouseVisible;
        if (Game.LockMouse) Mouse.SetPosition(Game.Window.ClientBounds.Width / 2, Game.Window.ClientBounds.Height / 2);
    }

    private int SlotSize => Math.Max(1, Math.Min(58, Math.Min((GraphicsDevice.Viewport.Width - 48) / 10 - 4,
        (GraphicsDevice.Viewport.Height - 150) / 4 - 9)));

    private Rectangle SlotBounds(int slot)
    {
        int size = SlotSize;
        int width = 10 * (size + 4) - 4;
        int left = (GraphicsDevice.Viewport.Width - width) / 2;
        int top = Math.Max(90, (GraphicsDevice.Viewport.Height - (4 * size + 72)) / 2);
        if (slot >= InventoryProtocol.StorageSlotCount)
            return new Rectangle(left + (width - (7 * (size + 4) - 4)) / 2 +
                (slot - InventoryProtocol.StorageSlotCount) * (size + 4), top + 20, size, size);
        return new Rectangle(left + slot % 10 * (size + 4),
            top + size + 55 + slot / 10 * (size + 4), size, size);
    }

    private Rectangle TabsBounds
    {
        get
        {
            var first = SlotBounds(0);
            var equipment = SlotBounds(InventoryProtocol.StorageSlotCount);
            return new Rectangle(first.X, Math.Max(0, equipment.Y - 94),
                Math.Max(1, GraphicsDevice.Viewport.Width - 2 * first.X), 28);
        }
    }

    private Rectangle CraftListBounds
    {
        get
        {
            var tabsBounds = TabsBounds;
            int y = tabsBounds.Bottom + 36;
            return new Rectangle(tabsBounds.X, y, tabsBounds.Width,
                Math.Max(0, GraphicsDevice.Viewport.Height - y - 50));
        }
    }

    private int VisibleRecipes => Math.Max(0, CraftListBounds.Height / 48);
    private Rectangle CraftButtonBounds(int row) => new(CraftListBounds.Right - Math.Min(100, CraftListBounds.Width / 3),
        CraftListBounds.Y + row * 48 + 4, Math.Min(96, CraftListBounds.Width / 3), 36);

    private RecipeDefinition[] AvailableRecipes() => own == null ? [] :
        recipes.Where(recipe => CraftingProtocol.HasIngredients(recipe, own.Slots) &&
            CraftingProtocol.HasOutputSpace(recipe, own.Slots)).ToArray();

    private int SlotAt(Point point)
    {
        for (int slot = 0; slot < InventoryProtocol.SlotCount; slot++)
            if (SlotBounds(slot).Contains(point)) return slot;
        return -1;
    }

    private Rectangle InventoryBounds
    {
        get
        {
            var top = TabsBounds;
            var first = SlotBounds(0);
            var last = SlotBounds(29);
            return new Rectangle(first.X - 8, Math.Max(0, top.Y - 8),
                last.Right - first.X + 16, last.Bottom - Math.Max(0, top.Y - 8) + 32);
        }
    }

    public override void Draw(GameTime gameTime)
    {
        if (!IsOpen || viewed == null) return;
        if (!viewed.ReadOnly && tabs.SelectedIndex == 1)
        {
            DrawCrafting();
            return;
        }
        Array.Clear(slotItems);
        Array.Clear(slotIcons);
        for (int slot = 0; slot < viewed.Slots.Length; slot++)
        {
            if (viewed.Slots[slot] is not { } entry || !ModLoader.TryGetItem(entry.ItemId, out var item))
                continue;
            slotItems[slot] = item;
            slotIcons[slot] = scene.ItemRenderer.GetIcon(item);
        }

        var texture = Utils.BlankTexture(GraphicsDevice);
        batch.Begin();
        batch.Draw(texture, GraphicsDevice.Viewport.Bounds, Color.Black * 0.78f);
        if (!viewed.ReadOnly)
        {
            tabs.Bounds = TabsBounds;
            tabs.Draw(batch, font, texture, Mouse.GetState().Position);
        }
        var first = SlotBounds(0);
        var equipment = SlotBounds(InventoryProtocol.StorageSlotCount);
        DrawFitted(viewed.ReadOnly ? "SLEEPER INVENTORY" : "INVENTORY", new Vector2(first.X, Math.Max(4, equipment.Y - 55)),
            Math.Max(1, GraphicsDevice.Viewport.Width - 2 * first.X), Color.White);
        string[] labels = ["Head", "Body", "Legs", "Boots", "Neck", "Ring", "Ring"];
        for (int i = 0; i < labels.Length; i++)
        {
            var bounds = SlotBounds(InventoryProtocol.StorageSlotCount + i);
            DrawFitted(labels[i], new Vector2(bounds.X, bounds.Y - 19), bounds.Width, new Color(157, 199, 205));
        }
        int hovered = SlotAt(Mouse.GetState().Position);
        for (int slot = 0; slot < InventoryProtocol.SlotCount; slot++)
        {
            var bounds = SlotBounds(slot);
            BackgroundColor = slot == hovered ? new Color(50, 80, 90) : new Color(28, 38, 48);
            BorderColor = slot == selected ? new Color(241, 193, 91) : new Color(90, 133, 145);
            BorderThickness = slot == selected ? 2 : 1;
            DrawBackground(batch, bounds);
            DrawBorder(batch, bounds);
            if (viewed.Slots[slot] is not { } entry) continue;
            if (slot == selected && selectedCount >= entry.Count) continue;
            if (slot == selected) entry = entry with { Count = entry.Count - selectedCount };
            var inner = new Rectangle(bounds.X + 3, bounds.Y + 3, Math.Max(1, bounds.Width - 6), Math.Max(1, bounds.Height - 6));
            var item = slotItems[slot];
            bool found = item != null;
            var iconTexture = slotIcons[slot];
            if (iconTexture != null) batch.Draw(iconTexture, inner, Color.White);
            else
            {
                batch.Draw(texture, inner, found ? item.Color : Color.DarkSlateGray);
                DrawFitted(found ? item.Icon : "?", new Vector2(bounds.X + 5, bounds.Y + 5), Math.Max(1, bounds.Width - 10), Color.White);
            }
            if (entry.Count > 1)
                DrawFitted(entry.Count.ToString(), new Vector2(bounds.X + 5, bounds.Bottom - Math.Min(20, bounds.Height)),
                    Math.Max(1, bounds.Width - 10), Color.White);
            DrawDurability(batch, texture, bounds, entry, found ? item : null);
        }
        if (selected is int picked && viewed.Slots[picked] is { } pickedItem)
        {
            var mouse = Mouse.GetState().Position;
            var cursor = new Rectangle(mouse.X + 8, mouse.Y + 8, SlotSize, SlotSize);
            if (slotIcons[picked] is { } icon) batch.Draw(icon, cursor, Color.White * 0.9f);
            else
            {
                batch.Draw(texture, cursor, slotItems[picked]?.Color ?? Color.DarkSlateGray);
                DrawFitted(slotItems[picked]?.Icon ?? "?", new Vector2(cursor.X + 4, cursor.Y + 4), cursor.Width - 8, Color.White);
            }
            if (selectedCount > 1)
                DrawFitted(selectedCount.ToString(), new Vector2(cursor.X + 4, cursor.Bottom - 20), cursor.Width - 8, Color.White);
            DrawDurability(batch, texture, cursor, pickedItem, slotItems[picked]);
        }
        if (hovered >= 0 && viewed.Slots[hovered] is { } hoveredItem)
        {
            string name = ModLoader.TryGetItem(hoveredItem.ItemId, out var definition) ? definition.Name : hoveredItem.ItemId;
            var bottom = SlotBounds(20).Bottom;
            DrawFitted(name, new Vector2(first.X, Math.Min(GraphicsDevice.Viewport.Height - 22, bottom + 12)),
                Math.Max(1, GraphicsDevice.Viewport.Width - 2 * first.X), Color.White);
        }
        else if (!viewed.ReadOnly)
        {
            var bottom = SlotBounds(20).Bottom;
            DrawFitted(predictionSuspended ? "Waiting for inventory confirmation from server." :
                "Click or drag items. Equipment requires matching gear.",
                new Vector2(first.X, Math.Min(GraphicsDevice.Viewport.Height - 22, bottom + 12)),
                Math.Max(1, GraphicsDevice.Viewport.Width - 2 * first.X), new Color(157, 199, 205));
        }
        batch.End();
    }

    private void DrawCrafting()
    {
        var texture = Utils.BlankTexture(GraphicsDevice);
        var available = AvailableRecipes();
        firstRecipe = Math.Clamp(firstRecipe, 0, Math.Max(0, available.Length - VisibleRecipes));
        batch.Begin();
        batch.Draw(texture, GraphicsDevice.Viewport.Bounds, Color.Black * 0.78f);
        tabs.Bounds = TabsBounds;
        tabs.Draw(batch, font, texture, Mouse.GetState().Position);
        var list = CraftListBounds;
        if (available.Length == 0)
            DrawFitted("No recipes available with your ingredients.", new Vector2(list.X, list.Y), list.Width, Color.LightGray);
        for (int row = 0; row < VisibleRecipes && firstRecipe + row < available.Length; row++)
        {
            var recipe = available[firstRecipe + row];
            var bounds = new Rectangle(list.X, list.Y + row * 48, list.Width, 44);
            BackgroundColor = new Color(28, 38, 48);
            BorderColor = new Color(90, 133, 145);
            BorderThickness = 1;
            DrawBackground(batch, bounds);
            DrawBorder(batch, bounds);
            string name = ModLoader.TryGetItem(recipe.OutputItemId, out var item) ? item.Name : recipe.OutputItemId;
            string ingredients = string.Join(", ", recipe.Ingredients.Select(entry => $"{entry.Count} {entry.ItemId}"));
            int textWidth = Math.Max(1, bounds.Width - CraftButtonBounds(row).Width - 14);
            DrawFitted($"{name} x{recipe.OutputCount} ({recipe.DurationMs / 1000f:0.0}s)",
                new Vector2(bounds.X + 5, bounds.Y + 2), textWidth, Color.White);
            DrawFitted(ingredients, new Vector2(bounds.X + 5, bounds.Y + 23), textWidth, Color.LightGray);
            var button = CraftButtonBounds(row);
            BackgroundColor = awaitingCraft ? Color.DimGray : new Color(40, 100, 91);
            DrawBackground(batch, button);
            DrawFitted("Craft", new Vector2(button.X + 5, button.Y + 7), Math.Max(1, button.Width - 10), Color.White);
        }
        string message = craftingRemaining > 0 ? $"{craftingMessage} {craftingRemaining:0.0}s" : craftingMessage;
        if (!string.IsNullOrEmpty(message))
            DrawFitted(message, new Vector2(list.X, GraphicsDevice.Viewport.Height - 28), list.Width, Color.White);
        batch.End();
    }

    internal static void DrawDurability(SpriteBatch batch, Texture2D texture, Rectangle bounds, InventorySlot entry, Item item)
    {
        if (entry.Durability is not int durability || item == null || item.MaxDurability <= 0 || bounds.Width < 10 || bounds.Height < 10)
            return;
        int width = bounds.Width - 8;
        float fraction = Math.Clamp((float)durability / item.MaxDurability, 0f, 1f);
        var bar = new Rectangle(bounds.X + 4, bounds.Bottom - 6, width, 3);
        batch.Draw(texture, bar, Color.Black);
        bar.Width = (int)Math.Ceiling(width * fraction);
        batch.Draw(texture, bar, Color.Lerp(Color.Red, Color.LimeGreen, fraction));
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