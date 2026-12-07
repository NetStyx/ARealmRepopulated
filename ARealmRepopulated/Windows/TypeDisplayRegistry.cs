namespace ARealmRepopulated.Windows;

/// <summary>
/// Acts as a collection for all the different types of ui elements which the user can dynamically created during scenario editing.
/// </summary>
public sealed class TypeDisplayRegistry<TItem, TDisplay> where TItem : class where TDisplay : class {
    private readonly record struct Registration(TDisplay Display, Func<TItem, string> Summary, Action<TItem> Draw);

    private readonly Dictionary<Type, Registration> _registrations = [];
    private readonly List<TDisplay> _types = [];
    private readonly Dictionary<TDisplay, Func<TItem>> _creates = [];

    public void Register<T>(TDisplay display, Func<T>? create = null, Func<T, string>? summary = null, Action<T>? draw = null) where T : TItem {
        var registration = new Registration(display,
            Summary: item => summary != null ? summary((T)item) : string.Empty,
            Draw: item => draw?.Invoke((T)item));

        _registrations.Add(typeof(T), registration);
        _types.Add(display);
        if (create != null)
            _creates.Add(display, () => create());
    }

    public TDisplay this[TItem item]
        => _registrations[item.GetType()].Display;

    public IReadOnlyList<TDisplay> Types
        => _types;

    public TItem Create(TDisplay type)
        => _creates[type]();

    public string Summary(TItem item)
        => _registrations[item.GetType()].Summary(item);

    public void Draw(TItem item)
        => _registrations[item.GetType()].Draw(item);
}
