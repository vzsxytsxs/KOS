using System.Windows;
using KosToolbox.Views;

namespace KosToolbox.ViewModels;

/// <summary>Asks the user to confirm a High-risk change. Tests replace it; the default shows <see cref="Dialog"/>.</summary>
public interface IRiskConfirmer
{
    /// <summary>True only when the user chose to go ahead.</summary>
    bool Confirm(string title, string consequence, string applyText);
}

/// <summary>The toolbox's own dark dialog (focus starts on Cancel). With no window to show it, nothing is confirmed.</summary>
public sealed class DialogRiskConfirmer : IRiskConfirmer
{
    public bool Confirm(string title, string consequence, string applyText)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return false;
        return dispatcher.CheckAccess() ? Dialog.Confirm(title, consequence, applyText) : dispatcher.Invoke(() => Dialog.Confirm(title, consequence, applyText));
    }
}
