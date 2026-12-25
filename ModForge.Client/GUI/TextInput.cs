using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using System;
using TextCopy;


namespace ModForge.Client.GUI
{
    public class TextInput : GUIElement
    {
        public TextInput(GameObject parent) : base(parent)
        {
            BackgroundColor = new Microsoft.Xna.Framework.Color(20, 20, 20, 180);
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
        public Microsoft.Xna.Framework.Color TextColor = new Microsoft.Xna.Framework.Color(255, 255, 255, 255);

        SpriteBatch spriteBatch;
        bool _focused = false;
        double _caretBlinkTimer = 0;
        bool _showCaret = true;
        
        // Track cursor position for proper caret display and paste insertion
        int _caretIndex = 0;
        bool _pasted = false;

        protected override void LoadContent()
        {
            spriteBatch = new SpriteBatch(GraphicsDevice);
            Font = Game.Content.Load<SpriteFont>("Orbitron");
            Game.Window.TextInput += OnTextInput;
            base.LoadContent();
            // Initialize caret index to current text length
            _caretIndex = Text.Length;
        }

        private void OnTextInput(object sender, TextInputEventArgs args)
        {
            char character = args.Character;
            if (!_focused || !Enabled || !Game.IsActive || char.IsControl(character) || char.IsSurrogate(character) ||
                Text.Length >= MaxLength || (CharacterAllowed != null && !CharacterAllowed(character))) return;
            
            // Insert at caret position instead of always appending
            string beforeCaret = Text.Substring(0, _caretIndex);
            string afterCaret = Text.Substring(_caretIndex);
            string newText = beforeCaret + character + afterCaret;
            Text = newText;
            _caretIndex++; // Move caret after the inserted character
            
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

            // Handle paste: Ctrl+Shift+V or Ctrl+V (on some systems)
            if (_focused && kb.IsKeyDown(Keys.LeftControl) && kb.IsKeyDown(Keys.V))
            {
                if(!_pasted)
                {
                    PasteClipboard();
                    _pasted = true;
                }
                
            }
            else _pasted = false;

            // Handle backspace with caret awareness
            if (_focused && kb.IsKeyDown(Keys.Back) && _oldKb.IsKeyUp(Keys.Back) && Text.Length > 0)
            {
                if (_caretIndex > 0)
                {
                    if (_caretIndex == Text.Length)
                    {
                        // Backspace at end moves caret and removes last char
                        _caretIndex--;
                    }
                    else
                    {
                        // Backspace at middle/end inserts nothing, moves caret
                        _caretIndex--;
                    }
                    Text = Text.Remove(_caretIndex);
                    TextChanged?.Invoke(Text);
                }
            }
            
            if (kb.IsKeyDown(Keys.Insert))
            {
                // Insert mode: paste into empty input or replace selected text
                string insertText = ClipboardService.GetText() ?? "";
                if (!string.IsNullOrEmpty(insertText) && Text.Length == 0)
                {
                    Text = insertText;
                    _caretIndex = Text.Length;
                    TextChanged?.Invoke(Text);
                }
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

        private void PasteClipboard()
        {
            string clipboardText = ClipboardService.GetText() ?? "";
            //string clipboardText = Clipboard.GetText();
            if (!string.IsNullOrEmpty(clipboardText))
            {
                // Limit paste to MaxLength - current text length
                int maxPaste = MaxLength - Text.Length;
                string pasteAmount = (clipboardText.Length > maxPaste) ? 
                                     clipboardText.Substring(0, maxPaste) : clipboardText;
                
                Text = Text.Substring(0, _caretIndex) + pasteAmount + Text.Substring(_caretIndex);
                _caretIndex += pasteAmount.Length;
                TextChanged?.Invoke(Text);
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
                new Vector2(Bounds.X + 5, Bounds.Y + 5), new Microsoft.Xna.Framework.Color(255, 255, 255, 255));

            // caret at cursor position (only in focused mode)
            if (_focused && _showCaret)
            {
                Vector2 textSize = Font.MeasureString(Text.Substring(0, _caretIndex));
                
                // Find which character's position the caret should be at
                char previousChar = (_caretIndex > 0) ? Text[_caretIndex - 1] : '\0';
                Vector2 charSize = Font.MeasureString(previousChar.ToString());
                
                Rectangle caret;
                if (charSize.X > 0 && _caretIndex < Text.Length)
                {
                    caret = new Rectangle(
                        (int)(Bounds.X + 5 + textSize.X + charSize.X),
                        (int)(Bounds.Y + 5),
                        2,
                        (int)Math.Min(charSize.Y, Bounds.Height))
                    {
                        Height = (int)Math.Min(Font.MeasureString(previousChar.ToString()).Y, 
                                              Font.MeasureString(Text.Substring(_caretIndex)).Y)
                    };
                }
                else if (_caretIndex == Text.Length)
                {
                    caret = new Rectangle(
                        (int)(Bounds.X + 5 + textSize.X),
                        (int)(Bounds.Y + 5),
                        2,
                        (int)Math.Max(Font.MeasureString(Text.Substring(0, _caretIndex)).Y, 
                                  Font.MeasureString(Text.Substring(_caretIndex)).Y));
                }
                else
                {
                    caret = new Rectangle(
                        (int)(Bounds.X + 5),
                        (int)(Bounds.Y + 5),
                        2,
                        (int)Font.MeasureString("").Y);
                }

                spriteBatch.Draw(rect, caret, new Microsoft.Xna.Framework.Color(255, 255, 255, 255));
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
}
