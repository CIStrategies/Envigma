using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
using System.Windows.Threading;
using Envigma.Core;
using Envigma.Wpf.Mvvm;
using Envigma.Wpf.Services;

namespace Envigma.Wpf.ViewModels;

public enum StatusKind
{
    Info,
    Success,
    Warning,
    Error,
}

public sealed class MainViewModel : ObservableObject
{
    public const string AfterChangeHint =
        "Programs you start from now on get it; restart open ones (the Claude app, Visual Studio, terminals) to give them the change.";

    private const string Mask = "••••••••••••••••••••";
    private static readonly TimeSpan RevealFor = TimeSpan.FromSeconds(15);

    private readonly DispatcherTimer _revealTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private DateTime _hideAt;
    private string _searchText = "";
    private bool _showWindowsVariables;
    private VariableItem? _selected;
    private string? _revealedValue;
    private string _editUsedIn = "";
    private string _editNotes = "";
    private string _status = "";
    private StatusKind _statusKind;
    private bool _isBusy;
    private bool _refreshing;

    public MainViewModel(VariableManager manager, ClipboardGuard clipboard)
    {
        Manager = manager;
        Clipboard = clipboard;
        ItemsView = CollectionViewSource.GetDefaultView(Items);
        ItemsView.Filter = item => IsVisible((VariableItem)item);

        _revealTimer.Tick += (_, _) =>
        {
            if (DateTime.UtcNow >= _hideAt)
                HideValue();
            else
                OnPropertyChanged(nameof(RevealCountdown));
        };
        Clipboard.AutoCleared += (_, _) => SetStatus("The copied value was taken off the clipboard.", StatusKind.Info);
    }

    public VariableManager Manager { get; }

    public ClipboardGuard Clipboard { get; }

    public ObservableCollection<VariableItem> Items { get; } = [];

    public ICollectionView ItemsView { get; }

    // ------------------------------------------------------------------ list and search

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
                RefreshView();
        }
    }

    public bool ShowWindowsVariables
    {
        get => _showWindowsVariables;
        set
        {
            if (SetProperty(ref _showWindowsVariables, value))
                RefreshView();
        }
    }

    /// <summary>
    /// "Does it exist?": when the search text is a usable name that no variable has, the list offers to add it.
    /// </summary>
    public string? MissingName
    {
        get
        {
            var name = SearchText.Trim();
            return VariableName.Problem(name) is null
                   && !Items.Any(item => item.IsSet && string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))
                ? name
                : null;
        }
    }

    /// <summary>"Nothing found" shows only when the list doesn't offer to add the searched name instead.</summary>
    public bool IsListEmpty => ItemsView.IsEmpty && MissingName is null;

    public string EmptyListText => SearchText.Trim().Length == 0
        ? "No variables yet."
        : $"No variable matches \"{SearchText.Trim()}\".";

    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    /// <summary>Reads the variables again; keeps the selection (by name) where it can.</summary>
    public void Refresh(string? select = null)
    {
        var keep = select ?? Selected?.Name;

        // While the list is rebuilt, the list box reports "nothing selected"; that must not drop the
        // selection's unsaved notes or shown value.
        _refreshing = true;
        try
        {
            Items.Clear();
            foreach (var summary in Manager.Summaries())
                Items.Add(new VariableItem(summary));
        }
        finally
        {
            _refreshing = false;
        }

        var match = keep is null ? null
            : Items.FirstOrDefault(item => string.Equals(item.Name, keep, StringComparison.OrdinalIgnoreCase));
        if (match is { IsWindowsVariable: true } && !ShowWindowsVariables)
            _showWindowsVariables = true;

        RefreshView();
        Selected = match;
    }

    private bool IsVisible(VariableItem item)
    {
        var search = SearchText.Trim();
        if (search.Length > 0 && string.Equals(item.Name, search, StringComparison.OrdinalIgnoreCase))
            return true;
        if (item.IsWindowsVariable && !ShowWindowsVariables)
            return false;
        return search.Length == 0
               || item.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
               || item.UsedIn.Contains(search, StringComparison.OrdinalIgnoreCase)
               || item.Notes.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    private void RefreshView()
    {
        ItemsView.Refresh();
        OnPropertyChanged(nameof(ShowWindowsVariables));
        OnPropertyChanged(nameof(MissingName));
        OnPropertyChanged(nameof(IsListEmpty));
        OnPropertyChanged(nameof(EmptyListText));
    }

    // ------------------------------------------------------------------ selection

    public VariableItem? Selected
    {
        get => _selected;
        set
        {
            if (_refreshing)
                return;

            var sameVariable = string.Equals(_selected?.Name, value?.Name, StringComparison.OrdinalIgnoreCase);
            if (!sameVariable)
                SavePendingDetails();
            var keepEdits = sameVariable && DetailsChanged;
            if (!SetProperty(ref _selected, value))
                return;

            if (!sameVariable)
                HideValue();
            if (!keepEdits)
            {
                EditUsedIn = value?.UsedIn ?? "";
                EditNotes = value?.Notes ?? "";
            }

            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(DetailsChanged));
        }
    }

    public bool HasSelection => Selected is not null;

    // ------------------------------------------------------------------ value

    public bool IsRevealed => _revealedValue is not null;

    public string ValueDisplay => _revealedValue ?? Mask;

    public string RevealCountdown => IsRevealed
        ? $"Hides again in {Math.Max(1, (int)Math.Ceiling((_hideAt - DateTime.UtcNow).TotalSeconds))} s"
        : "";

    public void ToggleValue()
    {
        if (IsRevealed)
        {
            HideValue();
            return;
        }

        if (ReadSelectedValue() is not { } value)
            return;

        _revealedValue = value;
        _hideAt = DateTime.UtcNow + RevealFor;
        _revealTimer.Start();
        NotifyValue();
    }

    public void HideValue()
    {
        _revealTimer.Stop();
        if (_revealedValue is null)
            return;
        _revealedValue = null;
        NotifyValue();
    }

    /// <summary>Copies the selected value; false when it no longer exists.</summary>
    public bool CopyValue()
    {
        if (ReadSelectedValue() is not { } value)
            return false;

        Clipboard.CopySecret(value);
        SetStatus(
            $"Copied {Selected!.Name}. It stays out of the clipboard history and comes off the clipboard in {ClipboardGuard.ClearAfter.TotalSeconds:0} seconds or when Envigma closes.",
            StatusKind.Success);
        return true;
    }

    /// <summary>Clears the clipboard and its history; false when Windows kept the history.</summary>
    public bool ClearClipboard()
    {
        var historyCleared = Clipboard.ClearAll();
        SetStatus(historyCleared
                ? "Cleared the clipboard and the clipboard history (pinned items stay: Windows keeps those)."
                : "Cleared the clipboard. Windows didn't clear the clipboard history; clear it in Win+V.",
            historyCleared ? StatusKind.Success : StatusKind.Warning);
        return historyCleared;
    }

    /// <summary>Reads the selected variable's value now, from Windows; null (with a message) when it's gone.</summary>
    public string? ReadSelectedValue()
    {
        if (Selected is null)
            return null;

        var value = Manager.Store.GetValue(Selected.Name);
        if (value is null)
        {
            SetStatus($"{Selected.Name} doesn't exist any more; the list was read again.", StatusKind.Warning);
            Refresh();
        }

        return value;
    }

    private void NotifyValue()
    {
        OnPropertyChanged(nameof(IsRevealed));
        OnPropertyChanged(nameof(ValueDisplay));
        OnPropertyChanged(nameof(RevealCountdown));
    }

    // ------------------------------------------------------------------ notes

    public string EditUsedIn
    {
        get => _editUsedIn;
        set
        {
            if (SetProperty(ref _editUsedIn, value))
                OnPropertyChanged(nameof(DetailsChanged));
        }
    }

    public string EditNotes
    {
        get => _editNotes;
        set
        {
            if (SetProperty(ref _editNotes, value))
                OnPropertyChanged(nameof(DetailsChanged));
        }
    }

    public bool DetailsChanged => Selected is not null
                                  && (EditUsedIn.Trim() != Selected.UsedIn || EditNotes.Trim() != Selected.Notes);

    /// <summary>Saves changed notes; called when a notes field loses focus, the selection moves, or the window closes.</summary>
    public void SaveDetails()
    {
        if (Selected is not { } selected || !DetailsChanged)
            return;

        var usedIn = EditUsedIn.Trim();
        var notes = EditNotes.Trim();
        Manager.SaveDetails(selected.Name, usedIn, notes);
        selected.ApplyNotes(usedIn, notes);
        OnPropertyChanged(nameof(DetailsChanged));
        SetStatus($"Saved the notes on {selected.Name}.", StatusKind.Success);
    }

    /// <summary>Saves changed notes before they would be lost; a failure shows in the status line.</summary>
    public void SavePendingDetails()
    {
        try
        {
            SaveDetails();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus($"Couldn't save the notes on {Selected?.Name}: {ex.Message}", StatusKind.Error);
        }
    }

    // ------------------------------------------------------------------ status line

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public StatusKind StatusKind
    {
        get => _statusKind;
        private set => SetProperty(ref _statusKind, value);
    }

    public void SetStatus(string text, StatusKind kind)
    {
        Status = text;
        StatusKind = kind;
    }
}
