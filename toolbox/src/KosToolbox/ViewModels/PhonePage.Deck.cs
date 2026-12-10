using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using KosToolbox.Core.Phone;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

public sealed class DeckRow(DeckButton button, ImageSource? icon, ICommand edit, ICommand remove, ICommand up, ICommand down)
{
    public string Id { get; } = button.Id;
    public string Name { get; } = button.Name;
    public string Line { get; } = (button.Unconfirmed ? Txt.DeckUnconfirmed + " " : "") + (string.IsNullOrWhiteSpace(button.Arguments) ? button.Path : $"{button.Path} {button.Arguments}");
    public ImageSource? Icon { get; } = icon;
    public ICommand EditCommand { get; } = edit;
    public ICommand RemoveCommand { get; } = remove;
    public ICommand UpCommand { get; } = up;
    public ICommand DownCommand { get; } = down;
}

/// <summary>
/// The Phone page's Stream Deck card: the buttons are set up only here (name, program, arguments, icon); the phone gets their ids, names and
/// icons. With no icon chosen, the program's own icon is used.
/// </summary>
public sealed partial class PhonePageViewModel
{
    IReadOnlyList<DeckRow> _deck = [];
    string? _editId, _editIcon;
    string _editName = "", _editPath = "", _editArguments = "";
    bool _iconChosen;
    ImageSource? _editIconImage;

    public IReadOnlyList<DeckRow> Deck { get => _deck; private set { Set(ref _deck, value); Raise(nameof(DeckIsEmpty)); Raise(nameof(DeckCount)); } }
    public bool DeckIsEmpty => _deck.Count == 0;
    /// <summary>On the closed group's line: how many of the buttons the phone can hold are set up.</summary>
    public string DeckCount => Txt.DeckCount(_deck.Count, PhoneDeck.MaxButtons);
    public string EditName { get => _editName; set => Set(ref _editName, value); }
    public string EditPath
    {
        get => _editPath;
        set { if (Set(ref _editPath, value) && !_iconChosen) ShowIcon(null); }
    }
    public string EditArguments { get => _editArguments; set => Set(ref _editArguments, value); }
    public ImageSource? EditIconImage { get => _editIconImage; private set => Set(ref _editIconImage, value); }
    public bool IsEditing => _editId is not null;
    public string SaveDeckText => IsEditing ? Txt.DeckSave : Txt.DeckAdd;

    public ICommand BrowseProgramCommand => _browse ??= new RelayCommand(BrowseProgram);
    public ICommand ChooseIconCommand => _chooseIcon ??= new RelayCommand(ChooseIcon);
    public ICommand ProgramIconCommand => _programIcon ??= new RelayCommand(() => { _iconChosen = false; ShowIcon(null); });
    public ICommand SaveDeckCommand => _saveDeck ??= new AsyncCommand(SaveDeckAsync, () => !_busy && !NeedsAdmin);
    public ICommand CancelEditCommand => _cancelEdit ??= new RelayCommand(ClearEditor);
    ICommand? _browse, _chooseIcon, _programIcon, _saveDeck, _cancelEdit;

    void ShowDeck() =>
        Deck = _state.Deck.Select(b => new DeckRow(b, DeckIcons.ToImage(b.Icon), new RelayCommand(() => Edit(b)), new AsyncCommand(() => RemoveDeckAsync(b)),
            new AsyncCommand(() => MoveDeckAsync(b, -1)), new AsyncCommand(() => MoveDeckAsync(b, +1)))).ToList();

    void Edit(DeckButton b)
    {
        _editId = b.Id;
        (EditName, _iconChosen) = (b.Name, b.Icon is not null);
        _editPath = b.Path;
        Raise(nameof(EditPath));
        EditArguments = b.Arguments;
        ShowIcon(b.Icon);
        Raise(nameof(IsEditing));
        Raise(nameof(SaveDeckText));
    }

    void ClearEditor()
    {
        (_editId, _iconChosen) = (null, false);
        EditName = EditArguments = "";
        _editPath = "";
        Raise(nameof(EditPath));
        ShowIcon(null);
        Raise(nameof(IsEditing));
        Raise(nameof(SaveDeckText));
    }

    /// <summary>The icon the button will have: the chosen one, else the program's own (made from the path as it is typed).</summary>
    void ShowIcon(string? chosen)
    {
        _editIcon = chosen ?? (PhoneDeck.PathProblem(_editPath) is null && File.Exists(_editPath) ? DeckIcons.FromProgram(_editPath) : null);
        EditIconImage = DeckIcons.ToImage(_editIcon);
    }

    void BrowseProgram()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Txt.ProgramsExeFilter, Title = Txt.DeckProgram };
        if (dialog.ShowDialog() != true) return;
        EditPath = dialog.FileName;
        if (string.IsNullOrWhiteSpace(EditName)) EditName = Path.GetFileNameWithoutExtension(dialog.FileName) is { Length: > PhoneDeck.MaxName } n ? n[..PhoneDeck.MaxName] : Path.GetFileNameWithoutExtension(dialog.FileName);
    }

    void ChooseIcon()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Txt.DeckIconFilter, Title = Txt.DeckIcon };
        if (dialog.ShowDialog() != true) return;
        if (DeckIcons.FromFile(dialog.FileName) is not { } icon) { Toasts.Show(Txt.DeckNoIcon, ToastKind.Warning); return; }
        _iconChosen = true;
        ShowIcon(icon);
    }

    async Task SaveDeckAsync()
    {
        var button = new DeckButton { Id = _editId ?? "", Name = EditName.Trim(), Path = EditPath.Trim(), Arguments = EditArguments.Trim(), Icon = _editIcon };
        _busy = true;
        try
        {
            if (await Task.Run(() => _svc.SaveDeck(button)) is { } problem) { Toasts.Show(problem, ToastKind.Warning); return; }
            Toasts.Show(Txt.DeckSaved(button.Name), ToastKind.Success);
            ClearEditor();
            _state = await Task.Run(_svc.Load);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            Toasts.Show(Txt.PhoneFailed(ex.Message), ToastKind.Error);
        }
        finally
        {
            _busy = false;
            Show();
        }
    }

    async Task RemoveDeckAsync(DeckButton b)
    {
        try
        {
            await Task.Run(() => _svc.RemoveDeck(b.Id));
            Toasts.Show(Txt.DeckRemoved(b.Name));
            if (_editId == b.Id) ClearEditor();
            _state = await Task.Run(_svc.Load);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            Toasts.Show(Txt.PhoneFailed(ex.Message), ToastKind.Error);
        }
        Show();
    }

    async Task MoveDeckAsync(DeckButton b, int by)
    {
        try
        {
            await Task.Run(() => _svc.MoveDeck(b.Id, by));
            _state = await Task.Run(_svc.Load);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            Toasts.Show(Txt.PhoneFailed(ex.Message), ToastKind.Error);
        }
        Show();
    }
}
