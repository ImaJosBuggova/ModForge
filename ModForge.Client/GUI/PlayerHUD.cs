using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Items;
using ModForge.Client.Scenes;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Client.GUI;

public class PlayerHUD(GameScene scene) : DrawableGameComponent(scene.Game)
{
    private SpriteBatch spriteBatch;
    private SpriteFont font;
    private const int SlotCount = 10;
    private const int SlotSize = 48;
    private const int SlotPadding = 4;
    private readonly Item[] slotItems = new Item[SlotCount];
    private readonly Texture2D[] slotIcons = new Texture2D[SlotCount];
    private int lastScrollValue;
    private int selectedSlot;
    private MouseState previousMouse;
    private bool respawnRequested;
    public int SelectedSlot => selectedSlot;
    public Item SelectedItem => scene.Inventory.ItemAt(selectedSlot);

    protected override void LoadContent()
    {
        spriteBatch = new SpriteBatch(GraphicsDevice);
        font = Game.Content.Load<SpriteFont>("Orbitron");
    }

    public override void Update(GameTime gameTime)
    {
        var mouse = Mouse.GetState();
        if (scene.Player.IsDead)
        {
            if (!respawnRequested && RespawnBounds().Contains(mouse.Position) &&
                mouse.LeftButton == ButtonState.Released && previousMouse.LeftButton == ButtonState.Pressed)
            {
                respawnRequested = Client.TrySend(new NetworkPacket(5, []));
            }
        }
        else if (scene.HasInitialState && !scene.IsPaused && Game.IsActive)
        {
            respawnRequested = false;
            int scrollDelta = lastScrollValue - mouse.ScrollWheelValue;
            if (scrollDelta > 0) selectedSlot = (selectedSlot + 1) % SlotCount;
            if (scrollDelta < 0) selectedSlot = (selectedSlot + SlotCount - 1) % SlotCount;
            var keyboard = Keyboard.GetState();
            for (int i = 0; i < 9; i++)
                if (keyboard.IsKeyDown(Keys.D1 + i)) selectedSlot = i;
            if (keyboard.IsKeyDown(Keys.D0)) selectedSlot = 9;
            if (scene.InputManager.IsJustPressed("Use") && SelectedItem is { } item)
            {
                try { item.Use(scene); }
                catch (Exception exception)
                {
                    Console.WriteLine($"Item '{item.Id}' failed: {exception}");
                    scene.Chat.AddMessage($"Could not use {item.Name}.");
                }
            }
        }
        lastScrollValue = mouse.ScrollWheelValue;
        previousMouse = mouse;
    }

    public override void Draw(GameTime gameTime)
    {
        Array.Clear(slotItems);
        Array.Clear(slotIcons);
        var inventory = scene.Inventory.Own;
        if (!scene.Player.IsDead && inventory != null)
        {
            for (int slot = 0; slot < SlotCount; slot++)
            {
                if (inventory.Slots[slot] is not { } entry) continue;
                var item = scene.Inventory.ItemAt(slot);
                slotItems[slot] = item;
                slotIcons[slot] = scene.ItemRenderer.GetIcon(item);
            }
        }

        var texture = Utils.BlankTexture(GraphicsDevice);
        int width = GraphicsDevice.Viewport.Width;
        int height = GraphicsDevice.Viewport.Height;
        spriteBatch.Begin();
        if (scene.VisualFeedback.LocalHitRemaining > 0)
            spriteBatch.Draw(texture, new Rectangle(0, 0, width, height), Color.Red * (scene.VisualFeedback.LocalHitRemaining / 0.3f * 0.25f));
        if (scene.Player.IsDead)
        {
            spriteBatch.Draw(texture, new Rectangle(0, 0, width, height), Color.Black * 0.75f);
            DrawCentered("You died", new Vector2(width / 2f, height / 2f - 85), Color.White);
            var bounds = RespawnBounds();
            spriteBatch.Draw(texture, bounds, respawnRequested ? Color.Gray : Color.LightGray);
            DrawCentered(respawnRequested ? "Respawning..." : "Respawn",
                new Vector2(bounds.Center.X, bounds.Center.Y), Color.Black);
        }
        else
        {
            int slotSize = Math.Max(1, Math.Min(SlotSize, (width - (SlotCount - 1) * SlotPadding) / SlotCount));
            int hotbarWidth = SlotCount * slotSize + (SlotCount - 1) * SlotPadding;
            int x = (width - hotbarWidth) / 2;
            int y = height - slotSize - 20;
            for (int i = 0; i < SlotCount; i++)
            {
                int slotX = x + i * (slotSize + SlotPadding);
                spriteBatch.Draw(texture, new Rectangle(slotX, y, slotSize, slotSize),
                    (i == selectedSlot ? Color.Gold : Color.DarkGray) * 0.85f);
                var entry = inventory?.Slots[i];
                if (entry != null)
                {
                    var item = slotItems[i];
                    var inner = new Rectangle(slotX + 3, y + 3, Math.Max(0, slotSize - 6), Math.Max(0, slotSize - 6));
                    var icon = slotIcons[i];
                    if (icon != null) spriteBatch.Draw(icon, inner, Color.White);
                    else
                    {
                        spriteBatch.Draw(texture, inner, item?.Color ?? Color.DarkSlateGray);
                        DrawFitted(item?.Icon ?? "?", new Vector2(slotX + slotSize / 2f, y + slotSize / 2f), Math.Max(1, slotSize - 8), Color.White);
                    }
                    if (entry.Count > 1)
                        DrawFitted(entry.Count.ToString(), new Vector2(slotX + slotSize / 2f, y + slotSize - 8), Math.Max(1, slotSize - 8), Color.White);
                    InventoryController.DrawDurability(spriteBatch, texture, new Rectangle(slotX, y, slotSize, slotSize), entry, item);
                }
            }
            if (SelectedItem is { } selected)
                DrawFitted(selected.Name, new Vector2(width / 2f, y - 45), Math.Max(1, width - 20), Color.White);
            int health = scene.Player.Stats.Get<int>("Health").Value;
            int maxHealth = scene.Player.Stats.Get<int>("MaxHealth").Value;
            int barWidth = 200;
            spriteBatch.Draw(texture, new Rectangle(x, y - 25, barWidth, 16), Color.DarkRed);
            int filled = maxHealth > 0 ? (int)(barWidth * Math.Clamp((float)health / maxHealth, 0, 1)) : 0;
            spriteBatch.Draw(texture, new Rectangle(x, y - 25, filled, 16), Color.Red);
            spriteBatch.DrawString(font, $"{health}/{maxHealth}", new Vector2(x + barWidth + 8, y - 27), Color.White);
            spriteBatch.Draw(texture, new Rectangle(width / 2 - 8, height / 2 - 1, 16, 2), Color.White);
            spriteBatch.Draw(texture, new Rectangle(width / 2 - 1, height / 2 - 8, 2, 16), Color.White);
        }
        spriteBatch.End();
    }

    private Rectangle RespawnBounds() =>
        new(GraphicsDevice.Viewport.Width / 2 - 120, GraphicsDevice.Viewport.Height / 2, 240, 50);

    private void DrawCentered(string text, Vector2 center, Color color) =>
        spriteBatch.DrawString(font, text, center - font.MeasureString(text) / 2, color);

    private void DrawFitted(string text, Vector2 center, float width, Color color)
    {
        var size = font.MeasureString(text);
        float scale = Math.Min(1f, width / Math.Max(1f, size.X));
        spriteBatch.DrawString(font, text, center - size * scale / 2, color, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) spriteBatch?.Dispose();
        base.Dispose(disposing);
    }
}
