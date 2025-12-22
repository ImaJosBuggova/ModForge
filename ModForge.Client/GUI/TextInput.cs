using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace ModForge.Client.GUI
{
    public class TextInput(GameObject parent) : Object2D(parent)
    {
        public string Text = "";
        public SpriteFont Font;
        public Texture2D rect = Utils.BlankTexture(parent.GraphicsDevice);
        public Color TextColor = Color.White;
        public Color BackgroundColor = new (20, 20, 20, 180);
        public Color BorderColor = Color.White;

        SpriteBatch spriteBatch;
        bool _focused = false;
        double _caretBlinkTimer = 0;
        bool _showCaret = true;

        protected override void LoadContent()
        {
            spriteBatch = new SpriteBatch(GraphicsDevice);
            Font = Game.Content.Load<SpriteFont>("Orbitron");
            base.LoadContent();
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
            return key switch
            {
                Keys.OemPeriod => '.',
                Keys.OemComma => ',',
                Keys.OemMinus => shift ? '_' : '-',
                Keys.OemPlus => shift ? '+' : '=',
                Keys.OemSemicolon => shift ? ':' : ';',
                Keys.OemQuotes => shift ? '"' : '\'',
                Keys.OemQuestion => shift ? '?' : '/',
                Keys.OemPipe => shift ? '|' : '\\',
                Keys.OemOpenBrackets => shift ? '{' : '[',
                Keys.OemCloseBrackets => shift ? '}' : ']',
                _ => '\0',
            };
        }

        public override void Draw(GameTime gameTime)
        {
            spriteBatch.Begin();

            // background
            //Texture2D rect = GetWhiteTexture();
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

        private void DrawBorder(SpriteBatch sb, Texture2D tex, Rectangle rect, int thickness, Color color)
        {
            sb.Draw(tex, new Rectangle(rect.Left, rect.Top, rect.Width, thickness), color); // top
            sb.Draw(tex, new Rectangle(rect.Left, rect.Bottom - thickness, rect.Width, thickness), color); // bottom
            sb.Draw(tex, new Rectangle(rect.Left, rect.Top, thickness, rect.Height), color); // left
            sb.Draw(tex, new Rectangle(rect.Right - thickness, rect.Top, thickness, rect.Height), color); // right
        }
    }
}
