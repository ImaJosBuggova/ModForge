using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace ModForge.Client;

internal abstract class ModForgePlatform : IDisposable
{
    protected TimeSpan _inactiveSleepTime = TimeSpan.FromMilliseconds(20.0);

    protected bool _needsToResetElapsedTime;

    private bool disposed;

    protected bool InFullScreenMode;

    private bool _isActive;

    private bool _isMouseVisible;

    private GameWindow _window;

    protected bool IsDisposed => disposed;

    //
    // Summary:
    //     When implemented in a derived class, reports the default GameRunBehavior for
    //     this platform.
    public abstract GameRunBehavior DefaultRunBehavior { get; }

    //
    // Summary:
    //     Gets the Game instance that owns this GamePlatform instance.
    public ModForge2 ModForge { get; private set; }

    public bool IsActive
    {
        get => _isActive;
        internal set
        {
            if (_isActive == value) return;
            
            _isActive = value;
            
            if(_isActive) Activated?.Invoke(this, EventArgs.Empty);
            else Deactivated?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool IsMouseVisible
    {
        get
        {
            return _isMouseVisible;
        }
        set
        {
            if (_isMouseVisible != value)
            {
                _isMouseVisible = value;
                OnIsMouseVisibleChanged();
            }
        }
    }

    public GameWindow Window
    {
        get
        {
            return _window;
        }
        protected set
        {
            if (_window == null)
            {
                
                Mouse.WindowHandle = value.Handle;
                TouchPanel.WindowHandle = value.Handle;
            }

            _window = value;
        }
    }

    public event EventHandler<EventArgs> AsyncRunLoopEnded;

    public event EventHandler<EventArgs> Activated;

    public event EventHandler<EventArgs> Deactivated;

    protected ModForgePlatform(ModForge2 modForge)
    {
        ArgumentNullException.ThrowIfNull(modForge);

        ModForge = modForge;
    }

    ~ModForgePlatform() => Dispose(disposing: false);

    //
    // Summary:
    //     Raises the AsyncRunLoopEnded event. This method must be called by derived classes
    //     when the asynchronous run loop they start has stopped running.
    protected void RaiseAsyncRunLoopEnded()
    {
        AsyncRunLoopEnded?.Invoke(this, EventArgs.Empty);
        //EventHelpers.Raise(this, this.AsyncRunLoopEnded, EventArgs.Empty);
    }

    //
    // Summary:
    //     Gives derived classes an opportunity to do work before any components are initialized.
    //     Note that the base implementation sets IsActive to true, so derived classes should
    //     either call the base implementation or set IsActive to true by their own means.
    public virtual void BeforeInitialize()
    {
        IsActive = true;
    }

    //
    // Summary:
    //     Gives derived classes an opportunity to do work just before the run loop is begun.
    //     Implementations may also return false to prevent the run loop from starting.
    public virtual bool BeforeRun()
    {
        return true;
    }

    //
    // Summary:
    //     When implemented in a derived, ends the active run loop.
    public abstract void Exit();

    //
    // Summary:
    //     When implemented in a derived, starts the run loop and blocks until it has ended.
    public abstract void RunLoop();

    //
    // Summary:
    //     When implemented in a derived, starts the run loop and returns immediately.
    public abstract void StartRunLoop();

    //
    // Summary:
    //     Gives derived classes an opportunity to do work just before Update is called
    //     for all IUpdatable components. Returning false from this method will result in
    //     this round of Update calls being skipped.
    //
    // Parameters:
    //   gameTime:
    public abstract bool BeforeUpdate(GameTime gameTime);

    //
    // Summary:
    //     Gives derived classes an opportunity to do work just before Draw is called for
    //     all IDrawable components. Returning false from this method will result in this
    //     round of Draw calls being skipped.
    //
    // Parameters:
    //   gameTime:
    public abstract bool BeforeDraw(GameTime gameTime);

    //
    // Summary:
    //     When implemented in a derived class, causes the game to enter full-screen mode.
    public abstract void EnterFullScreen();

    //
    // Summary:
    //     When implemented in a derived class, causes the game to exit full-screen mode.
    public abstract void ExitFullScreen();

    //
    // Summary:
    //     Gives derived classes an opportunity to modify Game.TargetElapsedTime before
    //     it is set.
    //
    // Parameters:
    //   value:
    //     The proposed new value of TargetElapsedTime.
    //
    // Returns:
    //     The new value of TargetElapsedTime that will be set.
    public virtual TimeSpan TargetElapsedTimeChanging(TimeSpan value)
    {
        return value;
    }

    //
    // Summary:
    //     Starts a device transition (windowed to full screen or vice versa).
    //
    // Parameters:
    //   willBeFullScreen:
    //     Specifies whether the device will be in full-screen mode upon completion of the
    //     change.
    public abstract void BeginScreenDeviceChange(bool willBeFullScreen);

    //
    // Summary:
    //     Completes a device transition.
    //
    // Parameters:
    //   screenDeviceName:
    //     Screen device name.
    //
    //   clientWidth:
    //     The new width of the game's client window.
    //
    //   clientHeight:
    //     The new height of the game's client window.
    public abstract void EndScreenDeviceChange(string screenDeviceName, int clientWidth, int clientHeight);

    //
    // Summary:
    //     Gives derived classes an opportunity to take action after Game.TargetElapsedTime
    //     has been set.
    public virtual void TargetElapsedTimeChanged() { }

    //
    // Summary:
    //     MSDN: Use this method if your game is recovering from a slow-running state, and
    //     ElapsedGameTime is too large to be useful. Frame timing is generally handled
    //     by the Game class, but some platforms still handle it elsewhere. Once all platforms
    //     rely on the Game class's functionality, this method and any overrides should
    //     be removed.
    public virtual void ResetElapsedTime() { }

    public virtual void Present() { }

    protected virtual void OnIsMouseVisibleChanged()
    {
    }

    //
    // Summary:
    //     Called by the GraphicsDeviceManager to notify the platform that the presentation
    //     parameters have changed.
    //
    // Parameters:
    //   pp:
    //     The new presentation parameters.
    internal virtual void OnPresentationChanged(PresentationParameters pp)
    {
    }

    //
    // Summary:
    //     Performs application-defined tasks associated with freeing, releasing, or resetting
    //     unmanaged resources.
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposed)
        {
            Mouse.WindowHandle = IntPtr.Zero;
            TouchPanel.WindowHandle = IntPtr.Zero;
            //Mouse.PrimaryWindow = null;
            //TouchPanel.PrimaryWindow = null;
            disposed = true;
        }
    }

    // internal static ModForgePlatform PlatformCreate(ModForge2 modForge)
    // {
    //     return new ModForgePlatform(modForge);
    // }
}

