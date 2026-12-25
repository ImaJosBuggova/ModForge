using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.API;

namespace ModForge.Client.API.GUI
{
    public class SelectInput : GUIElement
    {
        public SelectInput(GameObject parent) : base(parent) => BackgroundColor = Color.Black * 0.4f;

        public Dictionary<string, object> Values = [];
        public int SelectedIndex = 0;
        public object SelectedValue => Values.ElementAt(SelectedIndex).Value;
        public event Action<int> SelectionChanged;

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
            HandleInput(mouse.Position, _prevMouse.LeftButton == ButtonState.Released &&
                mouse.LeftButton == ButtonState.Pressed);

            _prevMouse = mouse;
        }

        public void HandleInput(Point position, bool justPressed)
        {
            UpdateButtonBounds();
            if (!justPressed || Values.Count == 0) return;
            if (_leftButton.Contains(position)) SelectedIndex = (SelectedIndex + Values.Count - 1) % Values.Count;
            else if (_rightButton.Contains(position)) SelectedIndex = (SelectedIndex + 1) % Values.Count;
            else return;
            SelectionChanged?.Invoke(SelectedIndex);
        }

        public override void Draw(GameTime gameTime)
        {
            spriteBatch.Begin();
            Draw(spriteBatch);
            spriteBatch.End();
        }

        public void Draw(SpriteBatch batch)
        {
            UpdateButtonBounds();
            DrawBackground(batch);
            if (Values.Count > 0)
            {
                DrawButton(batch, _leftButton, "<");
                DrawButton(batch, _rightButton, ">");
                string text = Values.ElementAt(Math.Clamp(SelectedIndex, 0, Values.Count - 1)).Key;
                Vector2 size = Font.MeasureString(text);
                Vector2 textPos = new(Bounds.X + (Bounds.Width - size.X) / 2f,
                    Bounds.Y + (Bounds.Height - size.Y) / 2f);
                batch.DrawString(Font, text, textPos, Color.White);
            }
            DrawBorder(batch);
        }

        public void SelectValue(string value)
        {
            int index = Values.Keys.ToList().IndexOf(value);
            if (index >= 0) SelectedIndex = index;
        }

        private void UpdateButtonBounds()
        {
            _leftButton = new Rectangle(Bounds.X, Bounds.Y, Bounds.Height, Bounds.Height);
            _rightButton = new Rectangle(Bounds.Right - Bounds.Height, Bounds.Y, Bounds.Height, Bounds.Height);
        }

        private void DrawButton(SpriteBatch batch, Rectangle rect, string symbol)
        {
            DrawClippedToBounds(batch, Texture, rect, Color.DarkGray * 0.8f);

            Vector2 size = Font.MeasureString(symbol);
            Vector2 pos = new(
                rect.X + (rect.Width - size.X) / 2f,
                rect.Y + (rect.Height - size.Y) / 2f
            );

            batch.DrawString(Font, symbol, pos, Color.White);
        }
    }
}
