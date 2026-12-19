using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Scenes;

namespace ModForge.Client.GUI
{
    public class SelectInput : GUIElement
    {
        public SelectInput(GameObject parent) : base(parent) => BackgroundColor = Color.Black * 0.4f;

        public Dictionary<string, object> Values = [];
        public int SelectedIndex = 0;

        public SpriteFont Font;

        private SpriteBatch spriteBatch;

        private MouseState _prevMouse;

        // Button hitboxes
        private Rectangle _leftButton;
        private Rectangle _rightButton;

        public Texture2D Texture
        {
            get => BackgroundTexture ?? Utils.BlankTexture(GraphicsDevice);
            set => BackgroundTexture = value;
        }

        protected override void LoadContent()
        {
            spriteBatch = new SpriteBatch(GraphicsDevice);
            Font = Game.Content.Load<SpriteFont>("Orbitron");

            base.LoadContent();
        }

        public override void Update(GameTime gameTime)
        {
            MouseState mouse = Microsoft.Xna.Framework.Input.Mouse.GetState();

            // Update button rectangles based on Bounds
            _leftButton = new Rectangle(Bounds.X, Bounds.Y, Bounds.Height, Bounds.Height);
            _rightButton = new Rectangle(Bounds.Right - Bounds.Height, Bounds.Y, Bounds.Height, Bounds.Height);

            // Click detection
            if (_prevMouse.LeftButton == ButtonState.Released &&
                mouse.LeftButton == ButtonState.Pressed)
            {
                Point mp = mouse.Position;

                if (_leftButton.Contains(mp))
                {
                    SelectedIndex--;
                    if (SelectedIndex < 0) SelectedIndex = Values.Count - 1;
                }
                else if (_rightButton.Contains(mp))
                {
                    SelectedIndex++;
                    if (SelectedIndex >= Values.Count) SelectedIndex = 0;
                }
            }

            _prevMouse = mouse;
        }

        public override void Draw(GameTime gameTime)
        {
            spriteBatch.Begin();

            DrawBackground(spriteBatch);

            if (Values.Count == 0)
            {
                DrawBorder(spriteBatch);
                spriteBatch.End();
                return;
            }

            // Draw buttons
            DrawButton(_leftButton, "<");
            DrawButton(_rightButton, ">");
            DrawBorder(spriteBatch);

            // Draw selected text
            string text = Values.ElementAt(SelectedIndex).Key;
            Vector2 size = Font.MeasureString(text);

            Vector2 textPos = new(
                Bounds.X + (Bounds.Width - size.X) / 2f,
                Bounds.Y + (Bounds.Height - size.Y) / 2f
            );

            spriteBatch.DrawString(Font, text, textPos, Color.White);

            spriteBatch.End();
        }

        private void DrawButton(Rectangle rect, string symbol)
        {
            // Background
            DrawClippedToBounds(spriteBatch, Texture, rect, Color.DarkGray * 0.8f);

            // Centered symbol
            Vector2 size = Font.MeasureString(symbol);
            Vector2 pos = new Vector2(
                rect.X + (rect.Width - size.X) / 2f,
                rect.Y + (rect.Height - size.Y) / 2f
            );

            spriteBatch.DrawString(Font, symbol, pos, Color.White);
        }
    }
}
