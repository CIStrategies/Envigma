using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Envigma.Core;
using Envigma.Wpf.Controls;
using Envigma.Wpf.Services;
using Envigma.Wpf.ViewModels;
using Envigma.Wpf.Views;
using Microsoft.Win32;

namespace Envigma.Wpf;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        // A shown value keeps the window out of screenshots and screen sharing.
        viewModel.PropertyChanged += OnViewModelPropertyChanged;

        // A maximized window without Windows' frame reaches past the screen edges by the resize border.
        StateChanged += (_, _) => RootBorder.Margin = WindowState == WindowState.Maximized
            ? new Thickness(SystemParameters.WindowResizeBorderThickness.Left + 1)
            : new Thickness(0);

        // Fit smaller screens (e.g. 1080p at 150 %).
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 16);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width - 16);
        MinHeight = Math.Min(MinHeight, Height);
        MinWidth = Math.Min(MinWidth, Width);
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.SavePendingDetails();
        _viewModel.HideValue();
        _viewModel.Clipboard.ClearIfStillOurs();
        base.OnClosed(e);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsRevealed))
            CaptureGuard.Exclude(this, _viewModel.IsRevealed);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            Run(() => _viewModel.Refresh());
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------------ value

    private void ToggleValue_Click(object sender, RoutedEventArgs e) => Run(_viewModel.ToggleValue);

    private void Copy_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        // The copy icon turns into a green check for a moment.
        if (_viewModel.CopyValue())
            Feedback.Play(CopyIdle, CopyDone, holdSeconds: 1.5);
    });

    private void ClearClipboard_Click(object sender, RoutedEventArgs e)
        => Run(() => ShowClearedFeedback(_viewModel.ClearClipboard()));

    /// <summary>
    /// The button answers on the spot: "Cleared" with a check (or "Clipboard only" with a warning when Windows
    /// kept the history) for two seconds, then fades back.
    /// </summary>
    private void ShowClearedFeedback(bool historyCleared)
    {
        var brush = (Brush)FindResource(historyCleared ? "SuccessBrush" : "WarningBrush");
        ClearDoneIcon.Text = historyCleared ? "" : "";
        ClearDoneIcon.Foreground = brush;
        ClearDoneText.Foreground = brush;
        ClearDoneText.Text = historyCleared ? "Cleared" : "Clipboard only";
        Feedback.Play(ClearIdle, ClearDone);
    }

    private void Notes_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => _viewModel.SavePendingDetails();

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var name = _viewModel.MissingName;
        ShowValueWindow(ValueWindow.ForNew(_viewModel.Manager, name));
    }

    private void AddMissing_Click(object sender, RoutedEventArgs e)
        => ShowValueWindow(ValueWindow.ForNew(_viewModel.Manager, _viewModel.MissingName));

    private void ChangeValue_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Selected is { } selected)
            ShowValueWindow(ValueWindow.ForChange(_viewModel.Manager, selected));
    }

    private void ShowValueWindow(ValueWindow window)
    {
        _viewModel.HideValue();
        window.Owner = this;
        var saved = window.ShowDialog() == true;

        Run(() =>
        {
            if (saved && window.SavedName is { } name)
            {
                _viewModel.SearchText = "";
                _viewModel.Refresh(name);
                _viewModel.SetStatus($"Saved {name}. {MainViewModel.AfterChangeHint}", StatusKind.Success);
            }
            else if (window.ShowExistingName is { } existing)
            {
                _viewModel.SearchText = "";
                _viewModel.Refresh(existing);
            }
        });
    }

    // ------------------------------------------------------------------ delete

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Selected is not { } selected)
            return;

        var answer = MessageBox.Show(this,
            $"Delete {selected.Name}?\n\nPrograms you start from now on won't find it, and Envigma forgets its notes. " +
            "The value can't be brought back unless you have it somewhere else.",
            "Delete variable", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
            return;

        _viewModel.HideValue();
        _viewModel.IsBusy = true;
        try
        {
            await Task.Run(() => _viewModel.Manager.Delete(selected.Name));
            _viewModel.Refresh();
            _viewModel.SetStatus($"Deleted {selected.Name}. Programs already running keep it until they are restarted.", StatusKind.Success);
        }
        catch (Exception ex)
        {
            _viewModel.SetStatus($"Couldn't delete {selected.Name}: {ex.Message}", StatusKind.Error);
        }
        finally
        {
            _viewModel.IsBusy = false;
        }
    }

    private void CopyOrRename_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Selected is not { IsSet: true } selected)
            return;

        _viewModel.SavePendingDetails();
        _viewModel.HideValue();
        var window = new CopyWindow(_viewModel.Manager, selected) { Owner = this };
        if (window.ShowDialog() != true || window.NewName is not { } newName)
            return;

        Run(() =>
        {
            _viewModel.SearchText = "";
            _viewModel.Refresh(newName);
            _viewModel.SetStatus(window.Renamed
                    ? $"Renamed {selected.Name} to {newName}. Programs you start from now on see only {newName}; open ones keep {selected.Name} until restarted."
                    : $"Copied {selected.Name} to {newName}. {MainViewModel.AfterChangeHint}",
                StatusKind.Success);
        });
    }

    private void Forget_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Selected is not { } selected)
            return;

        Run(() =>
        {
            _viewModel.Manager.Forget(selected.Name);
            _viewModel.Refresh();
            _viewModel.SetStatus($"Forgot the notes on {selected.Name}.", StatusKind.Success);
        });
    }

    // ------------------------------------------------------------------ export and import

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Selected is not { IsSet: true } selected)
            return;

        _viewModel.HideValue();
        var choices = _viewModel.Items
            .Where(item => item.IsSet && (!item.IsWindowsVariable || item == selected))
            .Select(item => item.Name);
        var window = new ExportWindow(_viewModel.Manager, _viewModel.Clipboard, choices, selected.Name) { Owner = this };
        if (window.ShowDialog() == true)
        {
            _viewModel.SetStatus(
                $"Exported {Count(window.ExportedCount)} to {window.ExportedPath}. Now give your colleague the passphrase another way than the file.",
                StatusKind.Success);
        }
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import from a colleague",
            Filter = $"Envigma exports (*{ExportFile.Extension})|*{ExportFile.Extension}|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) == true)
            OpenImport(dialog.FileName);
    }

    /// <summary>Opens the import window for a file (from the Import button, a drop, or the command line).</summary>
    public void OpenImport(string path)
    {
        _viewModel.HideValue();
        var window = new ImportWindow(_viewModel.Manager, path) { Owner = this };
        if (window.ShowDialog() != true)
            return;

        Run(() =>
        {
            _viewModel.SearchText = "";
            _viewModel.Refresh(window.ImportedNames.FirstOrDefault());
            _viewModel.SetStatus($"Imported {Count(window.ImportedNames.Count)}. {MainViewModel.AfterChangeHint}", StatusKind.Success);
        });
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = DroppedExport(e) is null ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (DroppedExport(e) is { } path)
        {
            e.Handled = true;
            Activate();
            Dispatcher.BeginInvoke(() => OpenImport(path));
        }
    }

    private static string? DroppedExport(DragEventArgs e)
        => e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files
           && files[0].EndsWith(ExportFile.Extension, StringComparison.OrdinalIgnoreCase)
            ? files[0]
            : null;

    // ------------------------------------------------------------------ helpers

    private static string Count(int variables) => variables == 1 ? "1 variable" : $"{variables} variables";

    /// <summary>Runs an action and shows a failure in the status line instead of a crash.</summary>
    private void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _viewModel.SetStatus(ex.Message, StatusKind.Error);
        }
    }
}
