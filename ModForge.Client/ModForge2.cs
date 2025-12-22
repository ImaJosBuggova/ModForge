using System;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace ModForge.Client;

public class ModForge2 : IDisposable
{
    //
    // Summary:
    //     Gets the Microsoft.Xna.Framework.Game.GraphicsDevice used for rendering by this
    //     Microsoft.Xna.Framework.Game.
    //
    // Exceptions:
    //   T:System.InvalidOperationException:
    //     There is no Microsoft.Xna.Framework.Graphics.GraphicsDevice attached to this
    //     Microsoft.Xna.Framework.Game.
    public GraphicsDevice GraphicsDevice
    {
        get
        {
            if (_graphicsDeviceService == null)
            {
                _graphicsDeviceService = (IGraphicsDeviceService)Services.GetService(typeof(IGraphicsDeviceService));
                if (_graphicsDeviceService == null)
                {
                    throw new InvalidOperationException("No Graphics Device Service");
                }
            }

            return _graphicsDeviceService.GraphicsDevice;
        }
    }

    //
    // Summary:
    //     The system window that this game is displayed on.
    public GameWindow Window => Platform.Window;

    internal bool Initialized => _initialized;

    internal GraphicsDeviceManager graphicsDeviceManager
    {
        get => _graphicsDeviceManager ??= (IGraphicsDeviceManager)Services.GetService(typeof(IGraphicsDeviceManager));
        // get
        // {
        //     if (_graphicsDeviceManager == null)
        //     {
        //         _graphicsDeviceManager = (IGraphicsDeviceManager)Services.GetService(typeof(IGraphicsDeviceManager));
        //     }

        //     return (GraphicsDeviceManager)_graphicsDeviceManager;
        // }
        set
        {
            if (_graphicsDeviceManager != null)
            {
                throw new InvalidOperationException("GraphicsDeviceManager already registered for this Game object");
            }

            _graphicsDeviceManager = value;
        }
    }

    //
    // Summary:
    //     Raised when the game gains focus.
    public event EventHandler<EventArgs> Activated;

    //
    // Summary:
    //     Raised when the game loses focus.
    public event EventHandler<EventArgs> Deactivated;

    readonly GameServiceContainer _services;
    IGraphicsDeviceManager _graphicsDeviceManager;
    IGraphicsDeviceService _graphicsDeviceService;
    ContentManager _content;
    ModForgePlatform Platform;
    bool _disposing, _disposed;

    public ModForge2()
    {
        _services = new GameServiceContainer();
        _content = new ContentManager(_services);
        Platform = new SdlModForgePlatform(this);
        Platform.Activated += OnActivated;
        Platform.Deactivated += OnDeactivated;
        _services.AddService(typeof(SdlModForgePlatform), Platform);
        FrameworkDispatcher.Update();
    }

    ~ModForge2() => Dispose();

    public void Run(GameRunBehavior runBehavior)
    {
        if (!Platform.BeforeRun())
        {
            BeginRun();
            _gameTimer = Stopwatch.StartNew();
            return;
        }

        if (!_initialized)
        {
            DoInitialize();
            _initialized = true;
        }

        BeginRun();
        _gameTimer = Stopwatch.StartNew();
        switch (runBehavior)
        {
            case GameRunBehavior.Asynchronous:
                Platform.AsyncRunLoopEnded += Platform_AsyncRunLoopEnded;
                Platform.StartRunLoop();
                break;
            case GameRunBehavior.Synchronous:
                DoUpdate(new GameTime());
                Platform.RunLoop();
                break;
            default:
                throw new ArgumentException($"Handling for the run behavior {runBehavior} is not implemented.");
        }
    }

    public virtual void Dispose()
    {
        if(_disposing || _disposed) return;

        _disposing = true;

        for (int i = 0; i < _components.Count; i++)
        {
            if (_components[i] is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }

        _components = null;

        if (_content != null)
        {
            _content.Dispose();
            _content = null;
        }

        if (_graphicsDeviceManager != null)
        {
            (_graphicsDeviceManager as GraphicsDeviceManager).Dispose();
            _graphicsDeviceManager = null;
        }

        GC.SuppressFinalize(this);

        _disposed = true;
    }
}

