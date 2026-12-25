using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ModForge.Client.API.Scenes;

namespace ModForge.Client.App;

public class ModForge : Game, ICollection<GameObject>
{
    public int Count => Components.Count;

    public bool IsReadOnly => false;

    public bool LockMouse { get; set; }
    private readonly GraphicsDeviceManager graphicsManager;
    private readonly FrameScheduler scheduler = new();
    private TimeSpan updateTotal;
    internal double UpdateRemainder => scheduler.UpdateRemainder;

    GameSettings GameSettings = AppData.Load<GameSettings>();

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
            SynchronizeWithVerticalRetrace = GameSettings.Current.VSync,
            PreferMultiSampling = false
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
        graphicsManager.PreferMultiSampling = settings.AntiAliasingSamples > 0;
        if (Scene is GameScene gameScene)
            gameScene.RebuildChunkMeshesAfterDeviceReset = true;
        graphicsManager.ApplyChanges();
        EnsureMultisampleCount(settings.AntiAliasingSamples);
        if (Scene != null) Scene.Camera.AspectRatio = GraphicsDevice.Viewport.AspectRatio;
    }

    public bool ApplyAntiAliasing(int samples)
    {
        var supported = GraphicsSelection.SupportedMultisampleCounts(GraphicsAdapter.DefaultAdapter);
        if (!supported.Contains(samples)) return false;
        int previous = GraphicsDevice.PresentationParameters.MultiSampleCount;
        try
        {
            if (Scene is GameScene gameScene)
                gameScene.RebuildChunkMeshesAfterDeviceReset = true;
            graphicsManager.PreferMultiSampling = samples > 0;
            graphicsManager.ApplyChanges();
            if (!EnsureMultisampleCount(samples))
                throw new InvalidOperationException("The graphics device did not apply the requested multisample count.");
            GameSettings.Current.AntiAliasingSamples = samples;
            GameSettings.Save();
            return true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or
            NoSuitableGraphicsDeviceException or NotSupportedException)
        {
            Console.Error.WriteLine($"Could not apply anti-aliasing setting: {exception.Message}");
            try
            {
                graphicsManager.PreferMultiSampling = previous > 0;
                graphicsManager.ApplyChanges();
                EnsureMultisampleCount(previous);
            }
            catch (Exception restoreException) when (restoreException is InvalidOperationException or ArgumentException or
                NoSuitableGraphicsDeviceException or NotSupportedException)
            {
                Console.Error.WriteLine($"Could not restore anti-aliasing setting: {restoreException.Message}");
            }
            return false;
        }
    }

    private bool EnsureMultisampleCount(int samples)
    {
        if (GraphicsDevice.PresentationParameters.MultiSampleCount == samples) return true;
        var parameters = GraphicsDevice.PresentationParameters;
        parameters.MultiSampleCount = samples;
        if (Scene is GameScene gameScene)
            gameScene.RebuildChunkMeshesAfterDeviceReset = true;
        GraphicsDevice.Reset(parameters);
        return GraphicsDevice.PresentationParameters.MultiSampleCount == samples;
    }

    public void ApplyVSync(bool enabled)
    {
        int samples = GameSettings.Current.AntiAliasingSamples;
        graphicsManager.SynchronizeWithVerticalRetrace = enabled;
        graphicsManager.PreferMultiSampling = samples > 0;
        if (Scene is GameScene gameScene)
            gameScene.RebuildChunkMeshesAfterDeviceReset = true;
        graphicsManager.ApplyChanges();
        EnsureMultisampleCount(samples);
    }

    protected override void Initialize()
    {
        base.Initialize();
        var supportedSamples = GraphicsSelection.SupportedMultisampleCounts(GraphicsAdapter.DefaultAdapter);
        if (!supportedSamples.Contains(GameSettings.Current.AntiAliasingSamples))
        {
            GameSettings.Current.AntiAliasingSamples = 0;
            GameSettings.Save();
        }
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
