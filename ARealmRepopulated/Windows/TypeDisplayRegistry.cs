namespace ARealmRepopulated.Windows;

// What the scenario editor shows for each type of TItem: TDisplay describes the type, Summary and Draw act on one item.
public sealed class TypeDisplayRegistry<TItem, TDisplay> where TItem : class where TDisplay : class {
    private readonly record struct Registration(TDisplay Display, Func<TItem, string> Summary, Action<TItem> Draw);

    private readonly Dictionary<Type, Registration> _registrations = [];
    private readonly List<TDisplay> _types = [];
    private readonly Dictionary<TDisplay, Func<TItem>> _creates = [];

    // create is left out for types the editor does not offer in a menu of its own.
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

    // In registration order.
    public IReadOnlyList<TDisplay> Types
        => _types;

    public TItem Create(TDisplay type)
        => _creates[type]();

    public string Summary(TItem item)
        => _registrations[item.GetType()].Summary(item);

    public void Draw(TItem item)
        => _registrations[item.GetType()].Draw(item);
}
