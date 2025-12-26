using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace ModForge.Client;

public enum MouseButton
{
    Left,
    Right,
    Middle
}

public class InputManager : GameComponent
{
    public static readonly Dictionary<string, dynamic> Bindings = new()
    {
        {"MoveForward", Keys.W},
        {"MoveLeft", Keys.A},
        {"MoveBackward", Keys.S},
        {"MoveRight", Keys.D},
        {"Jump", Keys.Space},
        {"Crouch", Keys.LeftShift},

        {"Hit", MouseButton.Left},
        {"Use", MouseButton.Right},

        {"Inventory", Keys.E}
    };

    KeyboardState currentKeyboard;
    KeyboardState previousKeyboard;

    MouseState currentMouse;
    MouseState previousMouse;

    public InputManager(ModForge modForge) : base(modForge)
    {
        
    }

    public override void Update(GameTime gameTime)
    {
        previousKeyboard = currentKeyboard;
        previousMouse = currentMouse;

        currentKeyboard = Keyboard.GetState();
        currentMouse = Mouse.GetState();

        base.Update(gameTime);
    }

    public bool IsPressed(string action)
    {
        if (!Bindings.TryGetValue(action, out var binding)) return false;

        if(binding is Keys key) return currentKeyboard.IsKeyDown(key);
        else if (binding is MouseButton btn)
        {
            switch(btn)
            {
                case MouseButton.Left: return currentMouse.LeftButton == ButtonState.Pressed;
                case MouseButton.Middle: return currentMouse.MiddleButton == ButtonState.Pressed;
                case MouseButton.Right: return currentMouse.RightButton == ButtonState.Pressed;
            }
        }

        return false;
    }
}