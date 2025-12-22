using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace ModForge.Client;

internal class SdlModForgePlatform : ModForgePlatform
{
    private readonly ModForge2 _game;

    private readonly List<Keys> _keys;

    private int _isExiting;

    private SdlWindow _view;

    private readonly List<string> _dropList;

    public override GameRunBehavior DefaultRunBehavior => GameRunBehavior.Synchronous;

    public SdlModForgePlatform(ModForge2 modForge)
        : base(modForge)
    {
        _game = modForge;
        _keys = new List<Keys>();
        Keyboard.SetKeys(_keys);
        Sdl.GetVersion(out Sdl.version);
        Sdl.Version version = new Sdl.Version
        {
            Major = 2,
            Minor = 0,
            Patch = 5
        };
        _ = Sdl.version < version;
        if (Sdl.version >= version && CurrentPlatform.OS == OS.Windows && Debugger.IsAttached)
        {
            Sdl.SetHint("SDL_WINDOWS_DISABLE_THREAD_NAMING", "1");
        }

        _dropList = new List<string>();
        Sdl.Init(12832);
        Sdl.DisableScreenSaver();
        base.Window = (_view = new SdlWindow(_game));
    }

    public override void BeforeInitialize()
    {
        SdlRunLoop();
        base.BeforeInitialize();
    }

    protected override void OnIsMouseVisibleChanged()
    {
        _view.SetCursorVisible(_game.IsMouseVisible);
    }

    internal override void OnPresentationChanged(PresentationParameters pp)
    {
        string displayName = Sdl.Display.GetDisplayName(Sdl.Window.GetDisplayIndex(base.Window.Handle));
        BeginScreenDeviceChange(pp.IsFullScreen);
        EndScreenDeviceChange(displayName, pp.BackBufferWidth, pp.BackBufferHeight);
    }

    public override void RunLoop()
    {
        Sdl.Window.Show(base.Window.Handle);
        while (true)
        {
            SdlRunLoop();
            ModForge.Tick();
            //base.Game.Tick();
            Threading.Run();
            GraphicsDevice.DisposeContexts();
            if (_isExiting <= 0 || !ShouldExit())
            {
                _isExiting = 0;
                continue;
            }

            break;
        }
    }

    private bool ShouldExit()
    {
        if (_keys.Contains(Keys.F4) && (_keys.Contains(Keys.LeftAlt) || _keys.Contains(Keys.RightAlt)))
        {
            return base.Window.AllowAltF4;
        }

        return true;
    }

    private unsafe void SdlRunLoop()
    {
        Sdl.Event _event;
        while (Sdl.PollEvent(out _event) == 1)
        {
            switch (_event.Type)
            {
                case Sdl.EventType.Quit:
                    ModForge.Exit();
                    //base.Game.Exit();
                    break;
                case Sdl.EventType.JoyDeviceAdded:
                    //Joystick.AddDevices();
                    break;
                case Sdl.EventType.JoyDeviceRemoved:
                    //Joystick.RemoveDevice(_event.JoystickDevice.Which);
                    break;
                case Sdl.EventType.ControllerDeviceRemoved:
                    //GamePad.RemoveDevice(_event.ControllerDevice.Which);
                    break;
                case Sdl.EventType.ControllerAxisMotion:
                case Sdl.EventType.ControllerButtonDown:
                case Sdl.EventType.ControllerButtonUp:
                    //GamePad.UpdatePacketInfo(_event.ControllerDevice.Which, _event.ControllerDevice.TimeStamp);
                    break;
                case Sdl.EventType.MouseWheel:
                    Mouse.ScrollY += _event.Wheel.Y * 120;
                    Mouse.ScrollX += _event.Wheel.X * 120;
                    break;
                case Sdl.EventType.KeyDown:
                    {
                        Keys keys2 = KeyboardUtil.ToXna(_event.Key.Keysym.Sym);
                        if (!_keys.Contains(keys2))
                        {
                            _keys.Add(keys2);
                        }

                        char c = (char)_event.Key.Keysym.Sym;
                        _view.OnKeyDown(new InputKeyEventArgs(keys2));
                        if (char.IsControl(c))
                        {
                            _view.OnTextInput(new TextInputEventArgs(c, keys2));
                        }

                        break;
                    }
                case Sdl.EventType.KeyUp:
                    {
                        Keys keys = KeyboardUtil.ToXna(_event.Key.Keysym.Sym);
                        _keys.Remove(keys);
                        _view.OnKeyUp(new InputKeyEventArgs(keys));
                        break;
                    }
                case Sdl.EventType.TextInput:
                    {
                        if (!_view.IsTextInputHandled)
                        {
                            break;
                        }

                        int num = 0;
                        int num2 = 0;
                        byte b = 0;
                        int num3 = 0;
                        int num4 = 0;
                        while ((b = Marshal.ReadByte((nint)_event.Text.Text, num)) != 0)
                        {
                            if (num3 == 0)
                            {
                                num3 = ((b < 192) ? 1 : ((b < 224) ? 2 : ((b >= 240) ? 4 : 3)));
                                num2 = 0;
                                num4 = 4;
                            }

                            num2 <<= 8;
                            num2 |= b;
                            num3--;
                            num4--;
                            if (num3 == 0)
                            {
                                num2 <<= num4 * 8;
                                int num5 = UTF8ToUnicode(num2);
                                if (num5 >= 0 && num5 < 65535)
                                {
                                    _view.OnTextInput(new TextInputEventArgs((char)num5, KeyboardUtil.ToXna(num5)));
                                }
                            }

                            num++;
                        }

                        break;
                    }
                case Sdl.EventType.WindowEvent:
                    if (_event.Window.WindowID == _view.Id)
                    {
                        switch (_event.Window.EventID)
                        {
                            case Sdl.Window.EventId.Resized:
                            case Sdl.Window.EventId.SizeChanged:
                                _view.ClientResize(_event.Window.Data1, _event.Window.Data2);
                                break;
                            case Sdl.Window.EventId.FocusGained:
                                base.IsActive = true;
                                break;
                            case Sdl.Window.EventId.FocusLost:
                                base.IsActive = false;
                                break;
                            case Sdl.Window.EventId.Moved:
                                _view.Moved();
                                break;
                            case Sdl.Window.EventId.Close:
                                ModForge.Exit();
                                break;
                        }
                    }

                    break;
                case Sdl.EventType.DropFile:
                    if (_event.Drop.WindowId == _view.Id)
                    {
                        string item = InteropHelpers.Utf8ToString(_event.Drop.File);
                        Sdl.Drop.SDL_Free(_event.Drop.File);
                        _dropList.Add(item);
                    }

                    break;
                case Sdl.EventType.DropComplete:
                    if (_event.Drop.WindowId == _view.Id && _dropList.Count > 0)
                    {
                        _view.OnFileDrop(new FileDropEventArgs(_dropList.ToArray()));
                        _dropList.Clear();
                    }

                    break;
            }
        }
    }

    private int UTF8ToUnicode(int utf8)
    {
        int num = utf8 & 0xFF;
        int num2 = (utf8 >> 8) & 0xFF;
        int num3 = (utf8 >> 16) & 0xFF;
        int num4 = (utf8 >> 24) & 0xFF;
        if (num4 < 128)
        {
            return num4;
        }

        if (num4 < 192)
        {
            return -1;
        }

        if (num4 < 224 && num3 >= 128 && num3 < 192)
        {
            return num4 % 32 * 64 + num3 % 64;
        }

        if (num4 < 240 && num3 >= 128 && num3 < 192 && num2 >= 128 && num2 < 192)
        {
            return num4 % 16 * 64 * 64 + num3 % 64 * 64 + num2 % 64;
        }

        if (num4 < 248 && num3 >= 128 && num3 < 192 && num2 >= 128 && num2 < 192 && num >= 128 && num < 192)
        {
            return num4 % 8 * 64 * 64 * 64 + num3 % 64 * 64 * 64 + num2 % 64 * 64 + num % 64;
        }

        return -1;
    }

    public override void StartRunLoop()
    {
        throw new NotSupportedException("The desktop platform does not support asynchronous run loops");
    }

    public override void Exit()
    {
        Interlocked.Increment(ref _isExiting);
    }

    public override bool BeforeUpdate(GameTime gameTime)
    {
        return true;
    }

    public override bool BeforeDraw(GameTime gameTime)
    {
        return true;
    }

    public override void EnterFullScreen()
    {
    }

    public override void ExitFullScreen()
    {
    }

    public override void BeginScreenDeviceChange(bool willBeFullScreen)
    {
        _view.BeginScreenDeviceChange(willBeFullScreen);
    }

    public override void EndScreenDeviceChange(string screenDeviceName, int clientWidth, int clientHeight)
    {
        _view.EndScreenDeviceChange(screenDeviceName, clientWidth, clientHeight);
    }

    public override void Present() => ModForge.GraphicsDevice?.Present();

    protected override void Dispose(bool disposing)
    {
        if (_view != null)
        {
            _view.Dispose();
            _view = null;
            //Joystick.CloseDevices();
            Sdl.Quit();
        }

        base.Dispose(disposing);
    }
}