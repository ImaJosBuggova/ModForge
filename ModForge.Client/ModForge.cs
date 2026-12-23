using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.Scenes;

namespace ModForge.Client;

public class ModForge : Game, ICollection<GameObject>
{
    public int Count => Components.Count;

    public bool IsReadOnly => false;

    public bool LockMouse { get; set; }
    private readonly GraphicsDeviceManager graphicsManager;
    private readonly FrameScheduler scheduler = new();
    private TimeSpan updateTotal;
    internal double UpdateRemainder => scheduler.UpdateRemainder;

    public Scene Scene
    {
        get => _scene;
        set
        {
            Clear();
            if(value == null) return;

            // Children are initialized (and registered) before the scene itself, so draw the scene first.
            value.DrawOrder = int.MinValue;
            Add(value);
            _scene = value;
        }
    }
    Scene _scene;

    public ModForge()
    {
        Content.RootDirectory = "Content";
        GameSettings.Load();

        graphicsManager = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = GameSettings.Current.ResolutionWidth,
            PreferredBackBufferHeight = GameSettings.Current.ResolutionHeight,
            SynchronizeWithVerticalRetrace = GameSettings.Current.VSync
        };
        Window.ClientSizeChanged += (_, _) =>
        {
            if (Scene != null && GraphicsDevice.Viewport.Height > 0)
                Scene.Camera.AspectRatio = GraphicsDevice.Viewport.AspectRatio;
        };
        IsFixedTimeStep = false;
        graphicsManager.ApplyChanges();

    }

    public void ApplyDisplaySettings()
    {
        var settings = GameSettings.Current;
        bool borderless = settings.WindowMode == WindowMode.Borderless;
        graphicsManager.HardwareModeSwitch = settings.WindowMode == WindowMode.Fullscreen;
        graphicsManager.IsFullScreen = settings.WindowMode != WindowMode.Windowed;
        Window.IsBorderless = borderless;
        if (borderless)
        {
            var desktop = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
            graphicsManager.PreferredBackBufferWidth = desktop.Width;
            graphicsManager.PreferredBackBufferHeight = desktop.Height;
        }
        else
        {
            graphicsManager.PreferredBackBufferWidth = settings.ResolutionWidth;
            graphicsManager.PreferredBackBufferHeight = settings.ResolutionHeight;
        }
        graphicsManager.ApplyChanges();
        if (Scene != null) Scene.Camera.AspectRatio = GraphicsDevice.Viewport.AspectRatio;
    }

    public void ApplyVSync(bool enabled)
    {
        graphicsManager.SynchronizeWithVerticalRetrace = enabled;
        graphicsManager.ApplyChanges();
    }

    protected override void Initialize()
    {
        base.Initialize();
        ApplyDisplaySettings();

        //GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
    }


    public void Add(GameObject item) => Components.Add(item);

    public void Clear()
    {
        foreach (var disposable in Components.OfType<IDisposable>().ToArray())
            disposable.Dispose();
        
        Components.Clear();
    }

    public bool Contains(GameObject item) => Components.Contains(item);

    public void CopyTo(GameObject[] array, int arrayIndex) => Components.CopyTo(array, arrayIndex);

    public bool Remove(GameObject item)
    {
        Components.Remove(item);
        item.Dispose();
        return true;
    }

    public IEnumerator<GameObject> GetEnumerator() => (IEnumerator<GameObject>)Components.GetEnumerator();

    protected override void Update(GameTime gameTime)
    {
        var (updates, step, draw, wait) = scheduler.Advance(gameTime.ElapsedGameTime.TotalSeconds,
            GameSettings.Current.MaxClientUps, GameSettings.Current.MaxFps);
        var elapsed = TimeSpan.FromSeconds(step);
        for (int i = 0; i < updates; i++)
        {
            updateTotal += elapsed;
            base.Update(new GameTime(updateTotal, elapsed));
            if (LockMouse) Mouse.SetPosition(Window.ClientBounds.Width / 2, Window.ClientBounds.Height / 2);
        }
        if (!draw) SuppressDraw();
        if (!draw && updates == 0)
        {
            if (wait >= 0.002) Thread.Sleep((int)(wait * 1000) - 1);
            else Thread.Yield();
        }
    }


    protected override void Draw(GameTime gameTime)
    {
        if (Scene is GameScene { HasInitialState: true } scene)
            scene.Player.UpdateRenderCamera(UpdateRemainder);
        GraphicsDevice.Clear(Color.CornflowerBlue);
        GraphicsDevice.DepthStencilState = DepthStencilState.Default;
        base.Draw(gameTime);
    }

    IEnumerator IEnumerable.GetEnumerator() => Components.GetEnumerator();
}
