namespace ARealmRepopulated.Windows;

// What the scenario editor shows for each type of TItem: TDisplay describes the type, Summary and Draw act on one item.
public abstract class TypeDisplayRegistry<TItem, TDisplay> where TItem : class where TDisplay : class {
    private readonly record struct Registration(TDisplay Display, Func<TItem, string> Summary, Action<TItem> Draw);

    private readonly Dictionary<Type, Registration> _registrations = [];
    private readonly List<TDisplay> _types = [];

    protected void Add<T>(TDisplay display, Func<TItem, string> summary, Action<TItem> draw) where T : TItem {
        _registrations.Add(typeof(T), new(display, summary, draw));
        _types.Add(display);
    }

    public TDisplay this[TItem item]
        => _registrations[item.GetType()].Display;

    // In registration order.
    public IReadOnlyList<TDisplay> Types
        => _types;

    public string Summary(TItem item)
        => _registrations[item.GetType()].Summary(item);

    public void Draw(TItem item)
        => _registrations[item.GetType()].Draw(item);
}
