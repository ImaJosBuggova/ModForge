using System;
using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.Framework;

namespace ModForge.Client;

internal class SdlWindow : Window, IDisposable
{
    public static Window Instance;

    public uint? Id;

    public bool IsFullScreen;

    internal readonly ModForge2 _game;

    private nint _handle;

    private nint _icon;

    private bool _disposed;

    private bool _resizable;

    private bool _borderless;

    private bool _willBeFullScreen;

    private bool _mouseVisible;

    private bool _hardwareSwitch;

    private string _screenDeviceName;

    private int _width;

    private int _height;

    private bool _wasMoved;

    private bool _supressMoved;

    public override bool AllowUserResizing
    {
        get
        {
            if (!IsBorderless)
            {
                return _resizable;
            }

            return false;
        }
        set
        {
            Sdl.Version version = new Sdl.Version
            {
                Major = 2,
                Minor = 0,
                Patch = 4
            };
            if (Sdl.version > version)
            {
                Sdl.Window.SetResizable(_handle, value);
                _resizable = value;
                return;
            }

            Sdl.Version version2 = version;
            throw new Exception("SDL " + version2.ToString() + " does not support changing resizable parameter of the window after it's already been created, please use a newer version of it.");
        }
    }

    public override Rectangle ClientBounds
    {
        get
        {
            Sdl.Window.GetPosition(Handle, out int x, out int y);
            return new Rectangle(x, y, _width, _height);
        }
    }

    public override Point Position
    {
        get
        {
            int x = 0;
            int y = 0;
            if (!IsFullScreen)
            {
                Sdl.Window.GetPosition(Handle, out x, out y);
            }

            return new Point(x, y);
        }
        set
        {
            Sdl.Window.SetPosition(Handle, value.X, value.Y);
            _wasMoved = true;
        }
    }

    public override DisplayOrientation CurrentOrientation => DisplayOrientation.Default;

    public override nint Handle => _handle;

    public override string ScreenDeviceName => _screenDeviceName;

    public override bool IsBorderless
    {
        get
        {
            return _borderless;
        }
        set
        {
            Sdl.Window.SetBordered(_handle, (!value) ? 1 : 0);
            _borderless = value;
        }
    }

    public SdlWindow(ModForge2 modForge)
    {
        _game = modForge;
        _screenDeviceName = "";
        Instance = this;
        _width = GraphicsDeviceManager.DefaultBackBufferWidth;
        _height = GraphicsDeviceManager.DefaultBackBufferHeight;
        Sdl.SetHint("SDL_VIDEO_MINIMIZE_ON_FOCUS_LOSS", "0");
        Sdl.SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");
        Assembly entryAssembly = Assembly.GetEntryAssembly();
        if (entryAssembly != null)
        {
            using Stream stream = entryAssembly.GetManifestResourceStream(entryAssembly.GetName().Name + ".Icon.bmp") ?? entryAssembly.GetManifestResourceStream("Icon.bmp") ?? typeof(SdlWindow).Assembly.GetManifestResourceStream("MonoGame.bmp");
            if (stream != null)
            {
                using BinaryReader binaryReader = new BinaryReader(stream);
                try
                {
                    nint src = Sdl.RwFromMem(binaryReader.ReadBytes((int)stream.Length), (int)stream.Length);
                    _icon = Sdl.LoadBMP_RW(src, 1);
                }
                catch
                {
                }
            }
        }

        _handle = Sdl.Window.Create("", 0, 0, GraphicsDeviceManager.DefaultBackBufferWidth, GraphicsDeviceManager.DefaultBackBufferHeight, 4105);
    }

    internal void CreateWindow()
    {
        int flags = 1546;
        if (_handle != IntPtr.Zero)
        {
            Sdl.Window.Destroy(_handle);
        }

        int num = 805240832;
        int num2 = 805240832;
        if (CurrentPlatform.OS == OS.Linux)
        {
            num |= GetMouseDisplay();
            num2 |= GetMouseDisplay();
        }

        _width = GraphicsDeviceManager.DefaultBackBufferWidth;
        _height = GraphicsDeviceManager.DefaultBackBufferHeight;
        _handle = Sdl.Window.Create((Title == null) ? AssemblyHelper.GetDefaultWindowTitle() : Title, num, num2, _width, _height, flags);
        Id = Sdl.Window.GetWindowId(_handle);
        if (_icon != IntPtr.Zero)
        {
            Sdl.Window.SetIcon(_handle, _icon);
        }

        Sdl.Window.SetBordered(_handle, (!_borderless) ? 1 : 0);
        Sdl.Window.SetResizable(_handle, _resizable);
        SetCursorVisible(_mouseVisible);
    }

    ~SdlWindow()
    {
        Dispose(disposing: false);
    }

    private static int GetMouseDisplay()
    {
        Sdl.Rectangle rect = default;
        Sdl.Mouse.GetGlobalState(out var x, out var y);
        int numVideoDisplays = Sdl.Display.GetNumVideoDisplays();
        for (int i = 0; i < numVideoDisplays; i++)
        {
            Sdl.Display.GetBounds(i, out rect);
            if (x >= rect.X && x < rect.X + rect.Width && y >= rect.Y && y < rect.Y + rect.Height)
            {
                return i;
            }
        }

        return 0;
    }

    public void SetCursorVisible(bool visible)
    {
        _mouseVisible = visible;
        Sdl.Mouse.ShowCursor(visible ? 1 : 0);
    }

    public override void BeginScreenDeviceChange(bool willBeFullScreen)
    {
        _willBeFullScreen = willBeFullScreen;
    }

    public override void EndScreenDeviceChange(string screenDeviceName, int clientWidth, int clientHeight)
    {
        _screenDeviceName = screenDeviceName;
        Rectangle clientBounds = ClientBounds;
        int displayIndex = Sdl.Window.GetDisplayIndex(Handle);
        Sdl.Display.GetBounds(displayIndex, out var rect);
        if (_willBeFullScreen != IsFullScreen || _hardwareSwitch != _game.graphicsDeviceManager.HardwareModeSwitch)
        {
            int num = (_game.graphicsDeviceManager.HardwareModeSwitch ? 1 : 4097);
            Sdl.Window.SetFullscreen(Handle, _willBeFullScreen ? num : 0);
            _hardwareSwitch = _game.graphicsDeviceManager.HardwareModeSwitch;
        }

        if (CurrentPlatform.OS == OS.Windows)
        {
            Sdl.SetHint("SDL_VIDEO_MINIMIZE_ON_FOCUS_LOSS", (_willBeFullScreen && _hardwareSwitch) ? "1" : "0");
        }

        if (!_willBeFullScreen || _game.graphicsDeviceManager.HardwareModeSwitch)
        {
            Sdl.Window.SetSize(Handle, clientWidth, clientHeight);
            _width = clientWidth;
            _height = clientHeight;
        }
        else
        {
            _width = rect.Width;
            _height = rect.Height;
        }

        int left = 0;
        int top = 0;
        Sdl.Window.GetBorderSize(_handle, out top, out left, out var right, out var bottom);
        int x = Math.Max(clientBounds.X + (clientBounds.Width - clientWidth) / 2, left);
        int y = Math.Max(clientBounds.Y + (clientBounds.Height - clientHeight) / 2, top);
        if (IsFullScreen && !_willBeFullScreen)
        {
            Sdl.Display.GetBounds(displayIndex, out rect);
            x = rect.X + rect.Width / 2 - clientWidth / 2;
            y = rect.Y + rect.Height / 2 - clientHeight / 2;
        }

        if ((Sdl.version > new Sdl.Version
        {
            Major = 2,
            Minor = 0,
            Patch = 4
        } || !AllowUserResizing) && !_wasMoved)
        {
            Sdl.Window.SetPosition(Handle, x, y);
        }

        if (IsFullScreen != _willBeFullScreen)
        {
            //OnClientSizeChanged(); <-- todo ovo je sjebano
        }

        IsFullScreen = _willBeFullScreen;
        _supressMoved = true;
    }

    internal void Moved()
    {
        if (_supressMoved)
        {
            _supressMoved = false;
        }
        else
        {
            _wasMoved = true;
        }
    }

    public void ClientResize(int width, int height)
    {
        if (_game.GraphicsDevice.PresentationParameters.BackBufferWidth != width || _game.GraphicsDevice.PresentationParameters.BackBufferHeight != height)
        {
            if (_game.GraphicsDevice.RasterizerState.ScissorTestEnable && _game.GraphicsDevice.ScissorRectangle == _game.GraphicsDevice.Viewport.Bounds)
            {
                _game.GraphicsDevice.ScissorRectangle = new Rectangle(0, 0, width, height);
            }

            _game.GraphicsDevice.PresentationParameters.BackBufferWidth = width;
            _game.GraphicsDevice.PresentationParameters.BackBufferHeight = height;
            _game.GraphicsDevice.Viewport = new Viewport(0, 0, width, height);
            Sdl.Window.GetSize(Handle, out _width, out _height);
            //EventHelpers.Raise(this, this.ClientSizeChanged, EventArgs.Empty);
            //OnClientSizeChanged();
        }
    }

    protected override void SetTitle(string title)
    {
        Sdl.Window.SetTitle(_handle, title);
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            Sdl.Window.Destroy(_handle);
            _handle = IntPtr.Zero;
            if (_icon != IntPtr.Zero)
            {
                Sdl.FreeSurface(_icon);
            }

            _disposed = true;
        }
    }

    protected internal override void SetSupportedOrientations(DisplayOrientation orientations)
    {
        
    }
}

internal static class AssemblyHelper
{
    public static string GetDefaultWindowTitle()
    {
        string text = string.Empty;
        Assembly entryAssembly = Assembly.GetEntryAssembly();
        if (entryAssembly != null)
        {
            try
            {
                AssemblyTitleAttribute assemblyTitleAttribute = (AssemblyTitleAttribute)Attribute.GetCustomAttribute(entryAssembly, typeof(AssemblyTitleAttribute));
                if (assemblyTitleAttribute != null)
                {
                    text = assemblyTitleAttribute.Title;
                }
            }
            catch
            {
            }

            if (string.IsNullOrEmpty(text))
            {
                text = entryAssembly.GetName().Name;
            }
        }

        return text;
    }

    public static byte[] GetDefaultWindowIcon()
    {
        Assembly entryAssembly = Assembly.GetEntryAssembly();
        if (entryAssembly != null)
        {
            using Stream stream = entryAssembly.GetManifestResourceStream(entryAssembly.GetName().Name + ".Icon.bmp") ?? entryAssembly.GetManifestResourceStream("Icon.bmp") ?? typeof(AssemblyHelper).Assembly.GetManifestResourceStream("MonoGame.bmp");
            if (stream != null)
            {
                using (BinaryReader binaryReader = new BinaryReader(stream))
                {
                    return binaryReader.ReadBytes((int)stream.Length);
                }
            }
        }

        return null;
    }
}