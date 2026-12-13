namespace ModForge.Core;

public abstract class Stat
{
    public event EventHandler? StatChanged;
    protected void OnStatChanged() => StatChanged?.Invoke(this, EventArgs.Empty);
}

public class Stat<T>(T value) : Stat
{
    private T _value = value;

    public T Value
    {
        get => _value;
        set
        {
            if (EqualityComparer<T>.Default.Equals(_value, value)) return;
            _value = value;
            OnStatChanged();
        }
    }
}

public sealed class StatCollection
{
    private readonly Dictionary<string, Stat> _stats = new(StringComparer.Ordinal);

    public void Add<T>(string name, T value) => _stats.Add(name, new Stat<T>(value));

    public Stat<T> Get<T>(string name) =>
        _stats.TryGetValue(name, out var stat) && stat is Stat<T> typed
            ? typed
            : throw new InvalidOperationException($"Stat '{name}' is missing or is not of type {typeof(T).Name}.");
}
