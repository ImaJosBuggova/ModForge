using System;
using System.Collections;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ModForge.Core;

namespace ModForge.Client;

public class GameObject : DrawableGameComponent, ICollection<GameObject>
{
    public new ModForge Game => (ModForge)base.Game;
    
    public readonly GameObject Parent;
    public StatCollection Stats { get; } = new();

    public int Count => children.Count;

    public bool IsReadOnly => false;

    readonly List<GameObject> children = [];

    public GameObject(ModForge modForge) : base(modForge) { }
    public GameObject(GameObject parent) : base(parent.Game) { Parent = parent; }

    public virtual void Add(GameObject item)
    {
        children.Add(item);
        Game.Components.Add(item);
        //item.Initialize();
    }

    protected virtual void AddLocal(GameObject item) => children.Add(item);

    public virtual void Clear()
    {
        foreach (var child in children)
        {
            Game.Components.Remove(child);
            child.Dispose();
        }

        children.Clear();
    }

    public bool Contains(GameObject item) => children.Contains(item);

    public void CopyTo(GameObject[] array, int arrayIndex) => children.CopyTo(array, arrayIndex);

    public virtual bool Remove(GameObject item)
    {
        children.Remove(item);
        Game.Components.Remove(item);
        item.Dispose();
        return true;
    }

    public IEnumerator<GameObject> GetEnumerator() => children.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => children.GetEnumerator();
}

public class Object2D(GameObject parent) : GameObject(parent)
{
    public Rectangle Bounds { get; set; }
}

public class Object3D(GameObject parent) : GameObject(parent)
{
    public Quaternion Rotation { get; set; }

    public Vector3 Scale { get; set; } = Vector3.One;

    public Matrix World { get; set; } = Matrix.Identity;

    public Vector3 Position
    {
        get => _position;
        set
        {
            _position = value;
            World = Matrix.CreateTranslation(_position);
            PositionChanged?.Invoke(this, EventArgs.Empty);
        }
    }
    Vector3 _position;

    public event EventHandler PositionChanged;
}