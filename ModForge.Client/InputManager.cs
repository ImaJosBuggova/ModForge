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
    public static readonly Dictionary<string, dynamic> Bindings = DefaultBindings();

    public static Dictionary<string, dynamic> DefaultBindings() => new()
    {
        {"MoveForward", Keys.W},
        {"MoveLeft", Keys.A},
        {"MoveBackward", Keys.S},
        {"MoveRight", Keys.D},
        {"Jump", Keys.Space},
        {"Sprint", Keys.LeftShift},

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

    public bool IsJustPressed(string action)
    {
        if (!Bindings.TryGetValue(action, out var binding)) return false;

        if(binding is Keys key) return currentKeyboard.IsKeyDown(key) && previousKeyboard.IsKeyUp(key);
        else if (binding is MouseButton btn) return isMouseDown(btn) && !wasMouseDown(btn);

        // if (binding.Key.HasValue)
        //     return currentKeyboard.IsKeyDown(binding.Key.Value)
        //         && previousKeyboard.IsKeyUp(binding.Key.Value);

        // if (binding.MouseButton.HasValue)
        //     return isMouseDown(binding.MouseButton.Value)
        //         && !wasMouseDown(binding.MouseButton.Value);

        return false;
    }

    public bool IsJustReleased(string action)
    {
        if (!Bindings.TryGetValue(action, out var binding)) return false;

        if (binding.Key.HasValue)
            return currentKeyboard.IsKeyUp(binding.Key.Value)
                && previousKeyboard.IsKeyDown(binding.Key.Value);

        if (binding.MouseButton.HasValue)
            return !isMouseDown(binding.MouseButton.Value)
                && wasMouseDown(binding.MouseButton.Value);

        return false;
    }

    bool isMouseDown(MouseButton button) => button switch
    {
        MouseButton.Left => currentMouse.LeftButton == ButtonState.Pressed,
        MouseButton.Right => currentMouse.RightButton == ButtonState.Pressed,
        MouseButton.Middle => currentMouse.MiddleButton == ButtonState.Pressed,
        _ => false
    };

    bool wasMouseDown(MouseButton button) => button switch
    {
        MouseButton.Left => previousMouse.LeftButton == ButtonState.Pressed,
        MouseButton.Right => previousMouse.RightButton == ButtonState.Pressed,
        MouseButton.Middle => previousMouse.MiddleButton == ButtonState.Pressed,
        _ => false
    };
}