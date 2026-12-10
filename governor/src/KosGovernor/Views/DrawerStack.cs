using System.Windows.Threading;

namespace KosGovernor.Views;

/// <summary>
/// The forms that were dialogs (the rule editor, the choice of processors, rules from open programs) show in one drawer at the
/// right of the main window. As a dialog did, <see cref="Show"/> returns only when the form is saved or cancelled, so who opens
/// one reads its answer on the next line; meanwhile the window draws the form on top and lets nothing behind it take a click or
/// a key. A form opened from another (the processors from the rule editor) covers it: only the one on top shows and can finish,
/// and the one under it is there again, as it was left, when the top one ends.
/// </summary>
public sealed class DrawerStack
{
    sealed class Entry(object form)
    {
        public object Form { get; } = form;
        public DispatcherFrame Frame { get; } = new();
        public bool Result;
    }

    /// <summary>The main window's drawer.</summary>
    public static DrawerStack Window { get; } = new();

    readonly List<Entry> _open = new();

    /// <summary>The form on top (the one that shows), or null.</summary>
    public object? Top => _open.Count == 0 ? null : _open[^1].Form;

    /// <summary>The form on top changed: the window shows it, or hides the drawer.</summary>
    public event Action? Changed;

    /// <summary>Shows the form and waits for it. True = saved; false = cancelled, also when no window draws the drawer or the app is closing.</summary>
    public bool Show(object form)
    {
        if (Changed is null) return false;
        var entry = new Entry(form);
        _open.Add(entry);
        Changed.Invoke();
        Dispatcher.PushFrame(entry.Frame);              // returns when the form finishes, or when the app shuts down
        if (_open.Remove(entry)) Changed?.Invoke();     // shut down with the form open: it never finished
        return entry.Result;
    }

    /// <summary>Save (true) or cancel (false) of the form on top; of any other form, nothing.</summary>
    public void Finish(object form, bool result)
    {
        if (_open.Count == 0 || !ReferenceEquals(_open[^1].Form, form)) return;
        var entry = _open[^1];
        _open.RemoveAt(_open.Count - 1);
        entry.Result = result;
        entry.Frame.Continue = false;
        Changed?.Invoke();
    }

    /// <summary>Cancels every open form, the top one first (the window closes, or shows another section or profile).</summary>
    public void CancelAll()
    {
        while (Top is { } form) Finish(form, false);
    }
}
