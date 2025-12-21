using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;

namespace ModForge.Client;

public class ModForge : Game, ICollection<GameObject>
{
    public int Count => Components.Count;

    public bool IsReadOnly => false;

    public ModForge()
    {
        _ = new GraphicsDeviceManager(this);
        Content.RootDirectory = "Content";
    }

    public void Add(GameObject item) => Components.Add(item);

    public void Clear()
    {
        foreach (var disposable in Components.OfType<IDisposable>())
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

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.CornflowerBlue);
        base.Draw(gameTime);
    }


    IEnumerator IEnumerable.GetEnumerator() => Components.GetEnumerator();
}
