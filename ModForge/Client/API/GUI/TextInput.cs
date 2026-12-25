using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using System;
using ModForge.Client.API;

namespace ModForge.Client.API.GUI;

public class TextInput : GUIElement
    {
        public TextInput(GameObject parent) : base(parent)
        {
            BackgroundColor = new Color(20, 20, 20, 180);
            BorderThickness = 2;
        }

        public string Text = "";
        public int MaxLength = int.MaxValue;
        public Func<char, bool> CharacterAllowed;
        public event Action<string> TextChanged;
        public SpriteFont Font;
        public Texture2D rect
        {
            get => BackgroundTexture ?? Utils.BlankTexture(GraphicsDevice);
            set => BackgroundTexture = value;
        }
        public Color TextColor = Color.White;

        SpriteBatch spriteBatch;
        bool _focused = false;
        double _caretBlinkTimer = 0;
        bool _showCaret = true;

        protected override void LoadContent()
        {
            spriteBatch = new SpriteBatch(GraphicsDevice);
            Font = Game.Content.Load<SpriteFont>("Orbitron");
            Game.Window.TextInput += OnTextInput;
            base.LoadContent();
        }

        private void OnTextInput(object sender, TextInputEventArgs args)
        {
            char character = args.Character;
            if (!_focused || !Enabled || !Game.IsActive || char.IsControl(character) || char.IsSurrogate(character) ||
                Text.Length >= MaxLength || (CharacterAllowed != null && !CharacterAllowed(character))) return;
            Text += character;
            TextChanged?.Invoke(Text);
        }

        public override void Update(GameTime gameTime)
        {
            MouseState mouse = Microsoft.Xna.Framework.Input.Mouse.GetState();
            KeyboardState kb = Keyboard.GetState();

            // Check focus
            Point mousePos = mouse.Position;
            bool wasFocused = _focused;
            if (mouse.LeftButton == ButtonState.Pressed &&
                Bounds.Contains(mousePos))
            {
                _focused = true;
            }
            else if (mouse.LeftButton == ButtonState.Pressed &&
                     !Bounds.Contains(mousePos))
            {
                _focused = false;
            }

            if (_focused && kb.IsKeyDown(Keys.Back) && _oldKb.IsKeyUp(Keys.Back) && Text.Length > 0)
            {
                Text = Text[..^1];
                TextChanged?.Invoke(Text);
            }
            _oldKb = kb;

            // caret blinking
            _caretBlinkTimer += gameTime.ElapsedGameTime.TotalSeconds;
            if (_caretBlinkTimer >= 0.5f)
            {
                _caretBlinkTimer = 0;
                _showCaret = !_showCaret;
            }
        }

        private KeyboardState _oldKb;

        public override void Draw(GameTime gameTime)
        {
            spriteBatch.Begin();

            DrawBackground(spriteBatch);
            DrawBorder(spriteBatch);

            // text
            spriteBatch.DrawString(Font, Text, 
                new Vector2(Bounds.X + 5, Bounds.Y + 5), TextColor);

            // caret
            if (_focused && _showCaret)
            {
                Vector2 size = Font.MeasureString(Text);
                Rectangle caret = new Rectangle(
                    (int)(Bounds.X + 5 + size.X),
                    (int)(Bounds.Y + 5),
                    2,
                    (int)size.Y
                );

                spriteBatch.Draw(rect, caret, TextColor);
            }

            spriteBatch.End();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Game.Window.TextInput -= OnTextInput;
                spriteBatch?.Dispose();
            }
            base.Dispose(disposing);
        }
    }