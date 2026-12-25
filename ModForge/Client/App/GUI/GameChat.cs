using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Scenes;
using ModForge.Core;
using ModForge.Core.Network;

namespace ModForge.Client.GUI;

public sealed class GameChat : DrawableGameComponent
{
    private readonly GameScene scene;
    private readonly List<(string Text, double Time)> messages = new();
    private SpriteBatch batch;
    private SpriteFont font;
    private KeyboardState previousKeyboard;
    private string input = "";
    private double elapsed;
    private bool suppressInput;

    public bool IsOpen { get; private set; }
    public bool BlocksGameplay => IsOpen || suppressInput;

    public GameChat(GameScene scene) : base(scene.Game)
    {
        this.scene = scene;
        UpdateOrder = -15;
        DrawOrder = 10;
    }

    protected override void LoadContent()
    {
        batch = new SpriteBatch(GraphicsDevice);
        font = Game.Content.Load<SpriteFont>("Orbitron");
        Game.Window.TextInput += OnTextInput;
    }

    public void AddMessage(string message)
    {
        string safe = new(message.Select(character => font.Characters.Contains(character) ? character : '?').ToArray());
        messages.Add((safe, elapsed));
        if (messages.Count > 100) messages.RemoveAt(0);
    }

    private void OnTextInput(object sender, TextInputEventArgs args)
    {
        if (!IsOpen || !Game.IsActive) return;
        char character = args.Character;
        if (!char.IsControl(character) && !char.IsSurrogate(character) &&
            Encoding.UTF8.GetByteCount(input) + Encoding.UTF8.GetByteCount(character.ToString()) <= ChatProtocol.MaxMessageBytes)
            input += character;
    }

    public override void Update(GameTime gameTime)
    {
        elapsed += gameTime.ElapsedGameTime.TotalSeconds;
        suppressInput = false;
        HandleKeyboard(Keyboard.GetState(), Game.IsActive);
    }

    internal void HandleKeyboard(KeyboardState keyboard, bool active)
    {
        if (scene.IsLoading || scene.Inventory?.BlocksGameplay == true)
        {
            previousKeyboard = keyboard;
            return;
        }
        bool enter = keyboard.IsKeyDown(Keys.Enter) && previousKeyboard.IsKeyUp(Keys.Enter);
        bool escape = keyboard.IsKeyDown(Keys.Escape) && previousKeyboard.IsKeyUp(Keys.Escape);
        if (active)
        {
            if (IsOpen)
            {
                if (enter)
                {
                    string message = input.Trim();
                    if (message.Length > 0)
                    {
                        if (!Client.TrySend(new(ChatProtocol.ClientMessage, Encoding.UTF8.GetBytes(message))))
                            AddMessage("Could not send message.");
                    }
                    input = "";
                    IsOpen = false;
                    suppressInput = true;
                }
                else if (escape)
                {
                    input = "";
                    IsOpen = false;
                    suppressInput = true;
                }
                else if (keyboard.IsKeyDown(Keys.Back) && previousKeyboard.IsKeyUp(Keys.Back) && input.Length > 0)
                    input = input[..^1];
            }
            else if (enter && scene.HasInitialState && !scene.IsMenuOpen)
                IsOpen = true;
        }
        previousKeyboard = keyboard;
    }

    public override void Draw(GameTime gameTime)
    {
        int width = Math.Max(1, Math.Min(650, GraphicsDevice.Viewport.Width - 40));
        int bottom = Math.Max(40, GraphicsDevice.Viewport.Height - 110);
        float lineHeight = font.LineSpacing + 5;
        int maxLines = Math.Max(1, Math.Min(8, (int)((bottom - 35) / lineHeight)));
        var lines = new List<string>();
        foreach (var message in messages.Where(message => IsOpen || elapsed - message.Time < 10))
        {
            string remaining = message.Text;
            while (remaining.Length > 0)
            {
                int length = FitLength(remaining, width - 18, false);
                lines.Add(remaining[..length]);
                remaining = remaining[length..];
            }
        }
        int start = Math.Max(0, lines.Count - maxLines);
        batch.Begin();
        float y = bottom - (lines.Count - start) * lineHeight;
        for (int index = start; index < lines.Count; index++)
        {
            batch.Draw(Utils.BlankTexture(GraphicsDevice), new Rectangle(15, (int)y, width, (int)lineHeight), Color.Black * 0.6f);
            batch.DrawString(font, lines[index], new Vector2(23, y + 2), Color.White);
            y += lineHeight;
        }
        if (IsOpen)
        {
            int visibleLength = FitLength(input, width - 18 - font.MeasureString("> _").X, true);
            string visible = new(input[^visibleLength..].Select(character => font.Characters.Contains(character) ? character : '?').ToArray());
            batch.Draw(Utils.BlankTexture(GraphicsDevice), new Rectangle(15, bottom + 3, width, (int)lineHeight + 4), Color.Black * 0.8f);
            batch.DrawString(font, "> " + visible + ((int)(elapsed * 2) % 2 == 0 ? "_" : ""), new Vector2(23, bottom + 6), Color.White);
        }
        batch.End();
    }

    private int FitLength(string text, float width, bool suffix)
    {
        if (text.Length == 0) return 0;
        int minimum = 0;
        int maximum = text.Length;
        while (minimum < maximum)
        {
            int middle = (minimum + maximum + 1) / 2;
            string part = suffix ? text[^middle..] : text[..middle];
            if (font.MeasureString(part).X <= width) minimum = middle;
            else maximum = middle - 1;
        }
        return suffix ? minimum : Math.Max(1, minimum);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Game.Window.TextInput -= OnTextInput;
            batch?.Dispose();
        }
        base.Dispose(disposing);
    }
}