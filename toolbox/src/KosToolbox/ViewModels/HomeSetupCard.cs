using System.Windows.Input;
using KosToolbox.Core.KosState;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using KosToolbox.Views;

namespace KosToolbox.ViewModels;

/// <summary>Home › Share my setup: reads this PC (the KOS state check included, off the UI thread), draws the card and opens its preview.</summary>
public sealed partial class HomeViewModel
{
    ICommand? _shareSetup;

    public ICommand ShareSetupCommand => _shareSetup ??= new AsyncCommand(ShareSetupAsync);
    /// <summary>What the card is made from (tests give their own).</summary>
    internal Func<SetupReadings> ReadSetup { get; set; } =
        () => SetupCard.Read(typeof(HomeViewModel).Assembly.GetName().Version?.ToString(3) ?? "?", () => KosCheck.Run());
    internal Action<SetupCardViewModel> ShowSetup { get; set; } = SetupCardWindow.Open;

    internal async Task ShareSetupAsync()
    {
        try
        {
            var model = SetupCard.Build(await Task.Run(ReadSetup));
            var image = SetupCardView.Render(model);
            ShowSetup(new SetupCardViewModel(model, image, SetupCardView.Png(image)));
        }
        catch (Exception ex)
        {
            Log.Warn($"Setup card: {ex}");
            Toasts.Show(Txt.CardFailed(ex.Message), ToastKind.Error);
        }
    }
}
