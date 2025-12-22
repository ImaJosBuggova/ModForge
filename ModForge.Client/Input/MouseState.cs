using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace ModForge.Client.Input;

public struct MouseState
{
    private const byte LeftButtonFlag = 1;

    private const byte RightButtonFlag = 2;

    private const byte MiddleButtonFlag = 4;

    private const byte XButton1Flag = 8;

    private const byte XButton2Flag = 16;

    private int _x;

    private int _y;

    private int _scrollWheelValue;

    private int _horizontalScrollWheelValue;

    private byte _buttons;

    //
    // Summary:
    //     Gets horizontal position of the cursor in relation to the window.
    public int X
    {
        get
        {
            return _x;
        }
        internal set
        {
            _x = value;
        }
    }

    //
    // Summary:
    //     Gets vertical position of the cursor in relation to the window.
    public int Y
    {
        get
        {
            return _y;
        }
        internal set
        {
            _y = value;
        }
    }

    //
    // Summary:
    //     Gets cursor position.
    public Point Position => new Point(_x, _y);

    //
    // Summary:
    //     Gets state of the left mouse button.
    public ButtonState LeftButton
    {
        get
        {
            if ((_buttons & 1) <= 0)
            {
                return ButtonState.Released;
            }

            return ButtonState.Pressed;
        }
        internal set
        {
            if (value == ButtonState.Pressed)
            {
                _buttons |= 1;
            }
            else
            {
                _buttons = (byte)(_buttons & -2);
            }
        }
    }

    //
    // Summary:
    //     Gets state of the middle mouse button.
    public ButtonState MiddleButton
    {
        get
        {
            if ((_buttons & 4) <= 0)
            {
                return ButtonState.Released;
            }

            return ButtonState.Pressed;
        }
        internal set
        {
            if (value == ButtonState.Pressed)
            {
                _buttons |= 4;
            }
            else
            {
                _buttons = (byte)(_buttons & -5);
            }
        }
    }

    //
    // Summary:
    //     Gets state of the right mouse button.
    public ButtonState RightButton
    {
        get
        {
            if ((_buttons & 2) <= 0)
            {
                return ButtonState.Released;
            }

            return ButtonState.Pressed;
        }
        internal set
        {
            if (value == ButtonState.Pressed)
            {
                _buttons |= 2;
            }
            else
            {
                _buttons = (byte)(_buttons & -3);
            }
        }
    }

    //
    // Summary:
    //     Returns cumulative scroll wheel value since the game start.
    //
    // Remarks:
    //     The current mouse wheel value is incremented when the wheel is scrolled up and
    //     decremented on scroll down. This is a real value showing the current position
    //     since the game started, to capture the delta, store the value and comnpare to
    //     the previous frame.
    public int ScrollWheelValue
    {
        get
        {
            return _scrollWheelValue;
        }
        internal set
        {
            _scrollWheelValue = value;
        }
    }

    //
    // Summary:
    //     Returns the cumulative horizontal scroll wheel value since the game start
    //
    // Remarks:
    //     The current mouse wheel value is incremented when the wheel is scrolled up and
    //     decremented on scroll down. This is a real value showing the current position
    //     since the game started, to capture the delta, store the value and comnpare to
    //     the previous frame.
    public int HorizontalScrollWheelValue
    {
        get
        {
            return _horizontalScrollWheelValue;
        }
        internal set
        {
            _horizontalScrollWheelValue = value;
        }
    }

    //
    // Summary:
    //     Gets state of the XButton1.
    public ButtonState XButton1
    {
        get
        {
            if ((_buttons & 8) <= 0)
            {
                return ButtonState.Released;
            }

            return ButtonState.Pressed;
        }
        internal set
        {
            if (value == ButtonState.Pressed)
            {
                _buttons |= 8;
            }
            else
            {
                _buttons = (byte)(_buttons & -9);
            }
        }
    }

    //
    // Summary:
    //     Gets state of the XButton2.
    public ButtonState XButton2
    {
        get
        {
            if ((_buttons & 0x10) <= 0)
            {
                return ButtonState.Released;
            }

            return ButtonState.Pressed;
        }
        internal set
        {
            if (value == ButtonState.Pressed)
            {
                _buttons |= 16;
            }
            else
            {
                _buttons = (byte)(_buttons & -17);
            }
        }
    }

    //
    // Summary:
    //     Initializes a new instance of the MouseState.
    //
    // Parameters:
    //   x:
    //     Horizontal position of the mouse in relation to the window.
    //
    //   y:
    //     Vertical position of the mouse in relation to the window.
    //
    //   scrollWheel:
    //     Mouse scroll wheel's value.
    //
    //   leftButton:
    //     Left mouse button's state.
    //
    //   middleButton:
    //     Middle mouse button's state.
    //
    //   rightButton:
    //     Right mouse button's state.
    //
    //   xButton1:
    //     XBUTTON1's state.
    //
    //   xButton2:
    //     XBUTTON2's state.
    //
    // Remarks:
    //     Normally Microsoft.Xna.Framework.Input.Mouse.GetState should be used to get mouse
    //     current state. The constructor is provided for simulating mouse input.
    public MouseState(int x, int y, int scrollWheel, ButtonState leftButton, ButtonState middleButton, ButtonState rightButton, ButtonState xButton1, ButtonState xButton2)
    {
        _x = x;
        _y = y;
        _scrollWheelValue = scrollWheel;
        _buttons = (byte)(((leftButton == ButtonState.Pressed) ? 1u : 0u) | (uint)((rightButton == ButtonState.Pressed) ? 2 : 0) | (uint)((middleButton == ButtonState.Pressed) ? 4 : 0) | (uint)((xButton1 == ButtonState.Pressed) ? 8 : 0) | (uint)((xButton2 == ButtonState.Pressed) ? 16 : 0));
        _horizontalScrollWheelValue = 0;
    }

    //
    // Summary:
    //     Initializes a new instance of the MouseState.
    //
    // Parameters:
    //   x:
    //     Horizontal position of the mouse in relation to the window.
    //
    //   y:
    //     Vertical position of the mouse in relation to the window.
    //
    //   scrollWheel:
    //     Mouse scroll wheel's value.
    //
    //   leftButton:
    //     Left mouse button's state.
    //
    //   middleButton:
    //     Middle mouse button's state.
    //
    //   rightButton:
    //     Right mouse button's state.
    //
    //   xButton1:
    //     XBUTTON1's state.
    //
    //   xButton2:
    //     XBUTTON2's state.
    //
    //   horizontalScrollWheel:
    //     Mouse horizontal scroll wheel's value.
    //
    // Remarks:
    //     Normally Microsoft.Xna.Framework.Input.Mouse.GetState should be used to get mouse
    //     current state. The constructor is provided for simulating mouse input.
    public MouseState(int x, int y, int scrollWheel, ButtonState leftButton, ButtonState middleButton, ButtonState rightButton, ButtonState xButton1, ButtonState xButton2, int horizontalScrollWheel)
    {
        _x = x;
        _y = y;
        _scrollWheelValue = scrollWheel;
        _buttons = (byte)(((leftButton == ButtonState.Pressed) ? 1u : 0u) | (uint)((rightButton == ButtonState.Pressed) ? 2 : 0) | (uint)((middleButton == ButtonState.Pressed) ? 4 : 0) | (uint)((xButton1 == ButtonState.Pressed) ? 8 : 0) | (uint)((xButton2 == ButtonState.Pressed) ? 16 : 0));
        _horizontalScrollWheelValue = horizontalScrollWheel;
    }

    //
    // Summary:
    //     Compares whether two MouseState instances are equal.
    //
    // Parameters:
    //   left:
    //     MouseState instance on the left of the equal sign.
    //
    //   right:
    //     MouseState instance on the right of the equal sign.
    //
    // Returns:
    //     true if the instances are equal; false otherwise.
    public static bool operator ==(MouseState left, MouseState right)
    {
        if (left._x == right._x && left._y == right._y && left._buttons == right._buttons && left._scrollWheelValue == right._scrollWheelValue)
        {
            return left._horizontalScrollWheelValue == right._horizontalScrollWheelValue;
        }

        return false;
    }

    //
    // Summary:
    //     Compares whether two MouseState instances are not equal.
    //
    // Parameters:
    //   left:
    //     MouseState instance on the left of the equal sign.
    //
    //   right:
    //     MouseState instance on the right of the equal sign.
    //
    // Returns:
    //     true if the objects are not equal; false otherwise.
    public static bool operator !=(MouseState left, MouseState right)
    {
        return !(left == right);
    }

    //
    // Summary:
    //     Compares whether current instance is equal to specified object.
    //
    // Parameters:
    //   obj:
    //     The MouseState to compare.
    public override bool Equals(object obj)
    {
        if (obj is MouseState)
        {
            return this == (MouseState)obj;
        }

        return false;
    }

    //
    // Summary:
    //     Gets the hash code for MouseState instance.
    //
    // Returns:
    //     Hash code of the object.
    public override int GetHashCode()
    {
        return (((((((_x * 397) ^ _y) * 397) ^ _scrollWheelValue) * 397) ^ _horizontalScrollWheelValue) * 397) ^ _buttons;
    }

    //
    // Summary:
    //     Returns a string describing the mouse state.
    public override string ToString()
    {
        string text;
        if (_buttons == 0)
        {
            text = "None";
        }
        else
        {
            text = string.Empty;
            if ((_buttons & 1) == 1)
            {
                text = ((text.Length <= 0) ? (text + "Left") : (text + " Left"));
            }

            if ((_buttons & 2) == 2)
            {
                text = (text.Length <= 0) ? (text + "Right") : (text + " Right");
            }

            if ((_buttons & 4) == 4)
            {
                text = (text.Length <= 0) ? (text + "Middle") : (text + " Middle");
            }

            if ((_buttons & 8) == 8)
            {
                text = (text.Length <= 0) ? (text + "XButton1") : (text + " XButton1");
            }

            if ((_buttons & 0x10) == 16)
            {
                text = (text.Length <= 0) ? (text + "XButton2") : (text + " XButton2");
            }
        }

        return "[MouseState X=" + _x + ", Y=" + _y + ", Buttons=" + text + ", Wheel=" + _scrollWheelValue + ", HWheel=" + _horizontalScrollWheelValue + "]";
    }
}