using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
        ApplyClientUps(GameSettings.Current.MaxClientUps);

        graphicsManager = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1920,
            PreferredBackBufferHeight = 1080,
            SynchronizeWithVerticalRetrace = GameSettings.Current.VSync
        };
        IsFixedTimeStep = true;
        graphicsManager.ApplyChanges();

    }

    public void ApplyClientUps(int updatesPerSecond)
    {
        if (updatesPerSecond is < 1 or > GameSettings.MaxClientUpsLimit)
            throw new ArgumentOutOfRangeException(nameof(updatesPerSecond));
        TargetElapsedTime = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / updatesPerSecond);
        IsFixedTimeStep = true;
    }

    public void ApplyVSync(bool enabled)
    {
        graphicsManager.SynchronizeWithVerticalRetrace = enabled;
        IsFixedTimeStep = true;
        graphicsManager.ApplyChanges();
    }

    protected override void Initialize()
    {
        base.Initialize();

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
        base.Update(gameTime);
        if(LockMouse) Mouse.SetPosition(Window.ClientBounds.Width / 2, Window.ClientBounds.Height / 2);
    }


    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.CornflowerBlue);
        GraphicsDevice.DepthStencilState = DepthStencilState.Default;
        base.Draw(gameTime);
    }

    IEnumerator IEnumerable.GetEnumerator() => Components.GetEnumerator();
}
