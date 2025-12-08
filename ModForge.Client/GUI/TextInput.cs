using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.BaseTypes;

namespace ModForge.Client.GUI
{
    public class TextInput : Object2D
    {
        public string Text = "";
        public SpriteFont Font;
        public Color TextColor = Color.White;
        public Color BackgroundColor = new Color(20, 20, 20, 180);
        public Color BorderColor = Color.White;

        SpriteBatch spriteBatch;
        bool _focused = false;
        double _caretBlinkTimer = 0;
        bool _showCaret = true;

        public TextInput(Game game) : base(game) { }

        protected override void LoadContent()
        {
            spriteBatch = new SpriteBatch(GraphicsDevice);
            Font = Game.Content.Load<SpriteFont>("Orbitron");
            base.LoadContent();
        }

        public override void Update(GameTime gameTime)
        {
            MouseState mouse = Mouse.GetState();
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

            if (_focused)
                HandleKeyboardInput(kb);

            // caret blinking
            _caretBlinkTimer += gameTime.ElapsedGameTime.TotalSeconds;
            if (_caretBlinkTimer >= 0.5f)
            {
                _caretBlinkTimer = 0;
                _showCaret = !_showCaret;
            }
        }

        private KeyboardState _oldKb;

        private void HandleKeyboardInput(KeyboardState kb)
        {
            foreach (Keys key in kb.GetPressedKeys())
            {
                if (_oldKb.IsKeyUp(key))
                {
                    // Backspace
                    if (key == Keys.Back && Text.Length > 0)
                    {
                        Text = Text[..^1];
                    }

                    // Space
                    else if (key == Keys.Space)
                    {
                        Text += " ";
                    }

                    // Letters + numbers
                    else
                    {
                        char c = ConvertKeyToChar(key, kb);
                        if (c != '\0')
                            Text += c;
                    }
                }
            }

            _oldKb = kb;
        }

       private char ConvertKeyToChar(Keys key, KeyboardState kb)
        {
            bool shift = kb.IsKeyDown(Keys.LeftShift) || kb.IsKeyDown(Keys.RightShift);
        
            // Letters
            if (key >= Keys.A && key <= Keys.Z)
                return shift ? key.ToString()[0] : char.ToLower(key.ToString()[0]);
        
            // Numbers (top row)
            if (key >= Keys.D0 && key <= Keys.D9)
            {
                string normal = "0123456789";
                string shifted = ")!@#$%^&*("; // shift variants
        
                int n = key - Keys.D0;
                return shift ? shifted[n] : normal[n];
            }
        
            // Numpad
            if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
                return (char)('0' + (key - Keys.NumPad0));
        
            // SPECIAL CHARACTERS (OEM)
            switch (key)
            {
                case Keys.OemPeriod:         return '.';            // .
                case Keys.OemComma:          return ',';            // ,
                case Keys.OemMinus:          return shift ? '_' : '-';
                case Keys.OemPlus:           return shift ? '+' : '=';
                case Keys.OemSemicolon:      return shift ? ':' : ';';
                case Keys.OemQuotes:         return shift ? '"' : '\'';
                case Keys.OemQuestion:       return shift ? '?' : '/';
                case Keys.OemPipe:           return shift ? '|' : '\\';
                case Keys.OemOpenBrackets:   return shift ? '{' : '[';
                case Keys.OemCloseBrackets:  return shift ? '}' : ']';
            }
        
            return '\0';
        }

        public override void Draw(GameTime gameTime)
        {
            spriteBatch.Begin();

            // background
            Texture2D rect = GetWhiteTexture();
            spriteBatch.Draw(rect, Bounds, BackgroundColor);

            // border
            DrawBorder(spriteBatch, rect, Bounds, 2, BorderColor);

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

        // Utility: make a 1×1 white texture
        private Texture2D _whiteTex;
        private Texture2D GetWhiteTexture()
        {
            if (_whiteTex == null)
            {
                _whiteTex = new Texture2D(GraphicsDevice, 1, 1);
                _whiteTex.SetData(new[] { Color.White });
            }
            return _whiteTex;
        }

        private void DrawBorder(SpriteBatch sb, Texture2D tex, Rectangle rect, int thickness, Color color)
        {
            sb.Draw(tex, new Rectangle(rect.Left, rect.Top, rect.Width, thickness), color); // top
            sb.Draw(tex, new Rectangle(rect.Left, rect.Bottom - thickness, rect.Width, thickness), color); // bottom
            sb.Draw(tex, new Rectangle(rect.Left, rect.Top, thickness, rect.Height), color); // left
            sb.Draw(tex, new Rectangle(rect.Right - thickness, rect.Top, thickness, rect.Height), color); // right
        }
    }
}
