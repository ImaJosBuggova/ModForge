using System;
using System.ComponentModel;
using Microsoft.Xna.Framework;
using ModForge.Client.Input;

namespace ModForge.Client.Framework;

//
// Summary:
//     The system window used by a Microsoft.Xna.Framework.Game.
public abstract class Window
{
    internal bool _allowAltF4 = true;

    private string _title;

    internal MouseState MouseState;

    //internal TouchPanelState TouchPanelState;

    //
    // Summary:
    //     Indicates if users can resize this Microsoft.Xna.Framework.GameWindow.
    [DefaultValue(false)]
    public abstract bool AllowUserResizing { get; set; }

    //
    // Summary:
    //     The client rectangle of the Microsoft.Xna.Framework.GameWindow.
    public abstract Rectangle ClientBounds { get; }

    //
    // Summary:
    //     Gets or sets a bool that enables usage of Alt+F4 for window closing on desktop
    //     platforms. Value is true by default.
    public virtual bool AllowAltF4
    {
        get
        {
            return _allowAltF4;
        }
        set
        {
            _allowAltF4 = value;
        }
    }

    //
    // Summary:
    //     The location of this window on the desktop, eg: global coordinate space which
    //     stretches across all screens. May be zero on platforms where it is not supported.
    public abstract Point Position { get; set; }

    //
    // Summary:
    //     The display orientation on a mobile device.
    public abstract DisplayOrientation CurrentOrientation { get; }

    //
    // Summary:
    //     The handle to the window used by the backend windowing service. For WindowsDX
    //     this is the Win32 window handle (HWND). For DesktopGL this is the SDL window
    //     handle.
    public abstract nint Handle { get; }

    //
    // Summary:
    //     The name of the screen the window is currently on.
    public abstract string ScreenDeviceName { get; }

    //
    // Summary:
    //     Gets or sets the title of the game window.
    public string Title
    {
        get
        {
            return _title;
        }
        set
        {
            if (_title != value)
            {
                SetTitle(value);
                _title = value;
            }
        }
    }

    //
    // Summary:
    //     Determines whether the border of the window is visible. Currently only supported
    //     on the WindowsDX and DesktopGL platforms.
    //
    // Exceptions:
    //   T:System.NotImplementedException:
    //     Thrown when trying to use this property on a platform other than WinowsDX or
    //     DesktopGL.
    public virtual bool IsBorderless
    {
        get
        {
            return false;
        }
        set
        {
            throw new NotImplementedException();
        }
    }

    internal bool IsTextInputHandled => this.TextInput != null;

    //
    // Summary:
    //     Raised when the user resized the window or the window switches from fullscreen
    //     mode to windowed mode or vice versa.
    public event EventHandler<EventArgs> ClientSizeChanged;

    //
    // Summary:
    //     Raised when Microsoft.Xna.Framework.GameWindow.CurrentOrientation changed.
    public event EventHandler<EventArgs> OrientationChanged;

    //
    // Summary:
    //     Raised when Microsoft.Xna.Framework.GameWindow.ScreenDeviceName changed.
    public event EventHandler<EventArgs> ScreenDeviceNameChanged;

    //
    // Summary:
    //     Use this event to user text input. This event is not raised by noncharacter keys
    //     except control characters such as backspace, tab, carriage return and escape.
    //     This event also supports key repeat.
    //
    // Remarks:
    //     This event is only supported on desktop platforms.
    public event EventHandler<TextInputEventArgs> TextInput;

    //
    // Summary:
    //     Buffered keyboard KeyDown event.
    public event EventHandler<InputKeyEventArgs> KeyDown;

    //
    // Summary:
    //     Buffered keyboard KeyUp event.
    public event EventHandler<InputKeyEventArgs> KeyUp;

    //
    // Summary:
    //     This event is raised when user drops a file into the game window
    //
    // Remarks:
    //     This event is only supported on desktop platforms.
    public event EventHandler<FileDropEventArgs> FileDrop;

    //
    // Summary:
    //     Create a Microsoft.Xna.Framework.GameWindow.
    protected Window()
    {
        //TouchPanelState = new TouchPanelState(this);
    }

    //
    // Summary:
    //     Called before a game switches from windowed to full screen mode or vice versa.
    //
    //
    // Parameters:
    //   willBeFullScreen:
    //     Indicates what mode the game will switch to.
    public abstract void BeginScreenDeviceChange(bool willBeFullScreen);

    //
    // Summary:
    //     Called when a transition from windowed to full screen or vice versa ends, or
    //     when the Microsoft.Xna.Framework.Graphics.GraphicsDevice is reset.
    //
    // Parameters:
    //   screenDeviceName:
    //     Name of the screen to move the window to.
    //
    //   clientWidth:
    //     The new width of the client rectangle.
    //
    //   clientHeight:
    //     The new height of the client rectangle.
    public abstract void EndScreenDeviceChange(string screenDeviceName, int clientWidth, int clientHeight);

    //
    // Summary:
    //     Called when a transition from windowed to full screen or vice versa ends, or
    //     when the Microsoft.Xna.Framework.Graphics.GraphicsDevice is reset.
    //
    // Parameters:
    //   screenDeviceName:
    //     Name of the screen to move the window to.
    public void EndScreenDeviceChange(string screenDeviceName)
    {
        EndScreenDeviceChange(screenDeviceName, ClientBounds.Width, ClientBounds.Height);
    }

    //
    // Summary:
    //     Called when the window gains focus.
    protected void OnActivated()
    {
    }

    internal void OnClientSizeChanged()
    {
        ClientSizeChanged?.Invoke(this, EventArgs.Empty);
        //EventHelpers.Raise(this, this.ClientSizeChanged, EventArgs.Empty);
    }

    //
    // Summary:
    //     Called when the window loses focus.
    protected void OnDeactivated()
    {
    }

    //
    // Summary:
    //     Called when Microsoft.Xna.Framework.GameWindow.CurrentOrientation changed. Raises
    //     the Microsoft.Xna.Framework.GameWindow.OnOrientationChanged event.
    protected void OnOrientationChanged()
    {
        OrientationChanged?.Invoke(this, EventArgs.Empty);
        //EventHelpers.Raise(this, this.OrientationChanged, EventArgs.Empty);
    }

    //
    // Summary:
    //     Called when the window needs to be painted.
    protected void OnPaint()
    {
    }

    //
    // Summary:
    //     Called when Microsoft.Xna.Framework.GameWindow.ScreenDeviceName changed. Raises
    //     the Microsoft.Xna.Framework.GameWindow.ScreenDeviceNameChanged event.
    protected void OnScreenDeviceNameChanged()
    {
        ScreenDeviceNameChanged?.Invoke(this, EventArgs.Empty);
        //EventHelpers.Raise(this, this.ScreenDeviceNameChanged, EventArgs.Empty);
    }

    //
    // Summary:
    //     Called when the window receives text input. Raises the Microsoft.Xna.Framework.GameWindow.TextInput
    //     event.
    //
    // Parameters:
    //   e:
    //     Parameters to the Microsoft.Xna.Framework.GameWindow.TextInput event.
    internal void OnTextInput(TextInputEventArgs e)
    {
        TextInput?.Invoke(this, e);
        //EventHelpers.Raise(this, this.TextInput, e);
    }

    internal void OnKeyDown(InputKeyEventArgs e)
    {
        KeyDown?.Invoke(this, e);
        //EventHelpers.Raise(this, this.KeyDown, e);
    }

    internal void OnKeyUp(InputKeyEventArgs e)
    {
        KeyUp?.Invoke(this, e);
        //EventHelpers.Raise(this, this.KeyUp, e);
    }

    internal void OnFileDrop(FileDropEventArgs e)
    {
        FileDrop?.Invoke(this, e);
        //EventHelpers.Raise(this, this.FileDrop, e);
    }

    //
    // Summary:
    //     Sets the supported display orientations.
    //
    // Parameters:
    //   orientations:
    //     Supported display orientations
    protected internal abstract void SetSupportedOrientations(DisplayOrientation orientations);

    //
    // Summary:
    //     Set the title of this window to the given string.
    //
    // Parameters:
    //   title:
    //     The new title of the window.
    protected abstract void SetTitle(string title);
}