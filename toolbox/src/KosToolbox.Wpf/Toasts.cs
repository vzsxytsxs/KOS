using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;

namespace KosToolbox.ViewModels;

public enum ToastKind { Success, Info, Warning, Error }

public sealed class ToastItem : ObservableObject
{
    public ToastItem(string message, ToastKind kind, string? actionText = null, Action? action = null)
    {
        ActionText = actionText;
        ActionCommand = new RelayCommand(() => { Toasts.Close(this); action?.Invoke(); });
        Message = message;
        Kind = kind;
        CloseCommand = new RelayCommand(() => Toasts.Close(this));
    }

    public string Message { get; }
    public ToastKind Kind { get; }
    public ICommand CloseCommand { get; }
    /// <summary>The notice's button ("Undo"): closes it and does that; null = no button.</summary>
    public string? ActionText { get; }
    public ICommand ActionCommand { get; }
    // Segoe MDL2/Fluent: done, information, warning, error.
    public string Icon => Kind switch { ToastKind.Success => "", ToastKind.Info => "", ToastKind.Warning => "", _ => "" };
}

/// <summary>Short notifications at the bottom of the window ("Applied", warnings, errors). They disappear on their own; errors stay longer.</summary>
public static class Toasts
{
    const int MaxVisible = 4;
    public static ObservableCollection<ToastItem> Items { get; } = new();

    /// <summary>Tests set it to see every toast without a window (null in the app).</summary>
    internal static Action<string, ToastKind>? Observer { get; set; }
    /// <summary>The same for a notice's button: its text and what it does.</summary>
    internal static Action<string, Action>? ActionObserver { get; set; }

    public static void Show(string? message, ToastKind kind = ToastKind.Success, string? actionText = null, Action? action = null)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        Observer?.Invoke(message, kind);
        if (actionText is not null && action is not null) ActionObserver?.Invoke(actionText, action);
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null) return;
        if (!dispatcher.CheckAccess()) { dispatcher.BeginInvoke(() => Show(message, kind, actionText, action)); return; }
        // The same repeated message (e.g. from a slider) does not stack.
        if (Items.LastOrDefault() is { } last && last.Message == message && last.Kind == kind) Items.Remove(last);
        var item = new ToastItem(message, kind, actionText, action);
        Items.Add(item);
        while (Items.Count > MaxVisible) Items.RemoveAt(0);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(kind is ToastKind.Error or ToastKind.Warning || action is not null ? 8 : 4) };
        timer.Tick += (_, _) => { timer.Stop(); Close(item); };
        timer.Start();
    }

    public static void Close(ToastItem item) => Items.Remove(item);

    /// <summary>Kind from the text when the page only knows "error or not".</summary>
    public static ToastKind KindOf(string message, bool error) =>
        error ? ToastKind.Error
        : new[] { "restart", "reboot", "reinici", "reiníci" }.Any(w => message.Contains(w, StringComparison.OrdinalIgnoreCase)) ? ToastKind.Warning // reinici/reiníci: the Portuguese texts
        : ToastKind.Success;
}
