using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Framework;
using MouseState = ModForge.Client.Input.MouseState;

namespace ModForge.Client;

//
// Summary:
//     Allows reading position and button click information from mouse.
public static class Mouse
{
    internal static Window PrimaryWindow;

    private static readonly MouseState _defaultState;

    internal static int ScrollX;

    internal static int ScrollY;
    
    /// <summary>
    /// Gets or sets the window handle for current mouse processing.
    /// </summary>
    public static nint WindowHandle
    {
        get
        {
            return PlatformGetWindowHandle();
        }
        set
        {
            PlatformSetWindowHandle(value);
        }
    }

    //
    // Summary:
    //     This API is an extension to XNA. Gets mouse state information that includes position
    //     and button presses for the provided window
    //
    // Returns:
    //     Current state of the mouse.
    public static MouseState GetState(Window window)
    {
        return PlatformGetState(window);
    }

    //
    // Summary:
    //     Gets mouse state information that includes position and button presses for the
    //     primary window
    //
    // Returns:
    //     Current state of the mouse.
    public static MouseState GetState()
    {
        if (PrimaryWindow != null)
        {
            return GetState(PrimaryWindow);
        }

        return _defaultState;
    }

    //
    // Summary:
    //     Sets mouse cursor's relative position to game-window.
    //
    // Parameters:
    //   x:
    //     Relative horizontal position of the cursor.
    //
    //   y:
    //     Relative vertical position of the cursor.
    public static void SetPosition(int x, int y)
    {
        PlatformSetPosition(x, y);
    }

    //
    // Summary:
    //     Sets the cursor image to the specified MouseCursor.
    //
    // Parameters:
    //   cursor:
    //     Mouse cursor to use for the cursor image.
    public static void SetCursor(MouseCursor cursor)
    {
        PlatformSetCursor(cursor);
    }

    private static nint PlatformGetWindowHandle()
    {
        return PrimaryWindow.Handle;
    }

    private static void PlatformSetWindowHandle(nint windowHandle)
    {
    }

    private static MouseState PlatformGetState(Window window)
    {
        Sdl.Window.GetWindowFlags(window.Handle);
        Sdl.Mouse.Button button = Sdl.Mouse.GetGlobalState(out int x, out int y);

        window.MouseState.LeftButton = ((button & Sdl.Mouse.Button.Left) != 0) ? ButtonState.Pressed : ButtonState.Released;
        window.MouseState.MiddleButton = ((button & Sdl.Mouse.Button.Middle) != 0) ? ButtonState.Pressed : ButtonState.Released;
        window.MouseState.RightButton = ((button & Sdl.Mouse.Button.Right) != 0) ? ButtonState.Pressed : ButtonState.Released;
        window.MouseState.XButton1 = ((button & Sdl.Mouse.Button.X1Mask) != 0) ? ButtonState.Pressed : ButtonState.Released;
        window.MouseState.XButton2 = ((button & Sdl.Mouse.Button.X2Mask) != 0) ? ButtonState.Pressed : ButtonState.Released;
        window.MouseState.HorizontalScrollWheelValue = ScrollX;
        window.MouseState.ScrollWheelValue = ScrollY;
        window.MouseState.X = x - window.ClientBounds.X;
        window.MouseState.Y = y - window.ClientBounds.Y;
        
        return window.MouseState;
    }

    private static void PlatformSetPosition(int x, int y)
    {
        PrimaryWindow.MouseState.X = x;
        PrimaryWindow.MouseState.Y = y;
        Sdl.Mouse.WarpInWindow(PrimaryWindow.Handle, x, y);
    }

    private static void PlatformSetCursor(MouseCursor cursor)
    {
        Sdl.Mouse.SetCursor(cursor.Handle);
    }
}