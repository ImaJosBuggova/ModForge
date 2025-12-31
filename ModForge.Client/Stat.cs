using System;

namespace ModForge.Client;

public abstract class Stat(object value)
{
    protected object _value = value;
    public event EventHandler StatChanged;
    protected void OnStatChanged() => StatChanged?.Invoke(this, EventArgs.Empty);
}

public class Stat<T>(T value) : Stat(value)
{
    public  T Value
    {
        get => (T)_value;
        set
        {
            _value = value;
            OnStatChanged();
        }
    }
}