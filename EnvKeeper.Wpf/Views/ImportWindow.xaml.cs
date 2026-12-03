using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using EnvKeeper.Core;
using EnvKeeper.Wpf.Services;
using Microsoft.Win32;

namespace EnvKeeper.Wpf.Views;

/// <summary>Opens an export file with its passphrase, shows what it would change, and imports the chosen variables.</summary>
public partial class ImportWindow : Window
{
    private readonly VariableManager _manager;
    private List<Row> _rows = [];

    public ImportWindow(VariableManager manager, string? path)
    {
        InitializeComponent();
        _manager = manager;
        FileBox.Text = path ?? "";

        // The passphrase is typed in plain sight: keep the window out of screen sharing.
        CaptureGuard.ExcludeWhileOpen(this);
        Loaded += (_, _) => Dispatcher.BeginInvoke(() => PassphraseBox.Focus(), DispatcherPriority.Input);
    }

    public IReadOnlyList<string> ImportedNames { get; private set; } = [];

    private void Choose_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import from a colleague",
            Filter = $"EnvKeeper exports (*{ExportFile.Extension})|*{ExportFile.Extension}|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) == true)
        {
            FileBox.Text = dialog.FileName;
            ClearResult();
            UpdateButtons();
        }
    }

    private void Passphrase_Changed(object sender, RoutedEventArgs e)
    {
        ClearResult();
        UpdateButtons();
    }

    private void Row_Click(object sender, RoutedEventArgs e) => UpdateButtons();

    private async void Open_Click(object sender, RoutedEventArgs e)
    {
        var path = FileBox.Text;
        var passphrase = PassphraseBox.Text;
        ClearResult();
        OpenButton.IsEnabled = false;
        OpenButton.Content = "Opening…";
        try
        {
            var file = await File.ReadAllBytesAsync(path);
            var content = await Task.Run(() => ExportFile.Read(file, passphrase));
            var items = _manager.CompareImport(content);

            _rows = items.Select(item => new Row(item)).ToList();
            Rows.ItemsSource = _rows;
            FromText.Text = $"From {content.From} · exported {content.ExportedAt.ToLocalTime().ToString("d MMM yyyy, HH:mm", CultureInfo.CurrentCulture)}. " +
                            "Compare a fingerprint with the sender to be sure it's the value they meant.";
            ResultPanel.Visibility = Visibility.Visible;
        }
        catch (ExportFileException ex)
        {
            ShowError(ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowError($"Couldn't read the file: {ex.Message}");
        }
        finally
        {
            OpenButton.Content = "Open";
            UpdateButtons();
        }
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var chosen = _rows.Where(row => row.IsChosen && row.CanChoose).Select(row => row.Item.Variable).ToList();
        if (chosen.Count == 0)
            return;

        ImportButton.IsEnabled = false;
        ImportButton.Content = "Importing…";
        var done = new List<string>();
        try
        {
            await Task.Run(() =>
            {
                foreach (var variable in chosen)
                {
                    _manager.Import(variable);
                    done.Add(variable.Name);
                }
            });
            ImportedNames = done;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            ShowError($"Imported {done.Count} of {chosen.Count}; then: {ex.Message}");
            ImportButton.Content = "Import";
            UpdateButtons();
        }
    }

    private void ClearResult()
    {
        _rows = [];
        Rows.ItemsSource = null;
        ResultPanel.Visibility = Visibility.Collapsed;
        ErrorText.Visibility = Visibility.Collapsed;
    }

    private void UpdateButtons()
    {
        OpenButton.IsEnabled = FileBox.Text.Length > 0 && PassphraseBox.Text.Trim().Length > 0;
        ImportButton.IsEnabled = _rows.Any(row => row.IsChosen && row.CanChoose);
        OpenButton.IsDefault = _rows.Count == 0;
        ImportButton.IsDefault = _rows.Count > 0;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    /// <summary>One variable of the file as the window shows it. Holds no value.</summary>
    private sealed class Row(ImportItem item)
    {
        public ImportItem Item { get; } = item;

        public string Name => Item.Variable.Name;

        public string UsedIn => Item.Variable.UsedIn;

        public bool HasUsedIn => UsedIn.Length > 0;

        /// <summary>New ones are ticked; a different value here is replaced only when ticked on purpose.</summary>
        public bool IsChosen { get; set; } = item.State == ImportState.New;

        public bool CanChoose => Item.State != ImportState.Same;

        public string StateText => Item.State switch
        {
            ImportState.New => $"New on this computer · fingerprint {Item.FileFingerprint}",
            ImportState.Same => $"Already here with the same value · fingerprint {Item.FileFingerprint}",
            _ => $"Different here: yours {Item.CurrentFingerprint}, the file's {Item.FileFingerprint}. Tick it to replace yours.",
        };

        public Brush StateBrush => (Brush)Application.Current.FindResource(Item.State switch
        {
            ImportState.New => "SuccessBrush",
            ImportState.Same => "TextSecondaryBrush",
            _ => "WarningBrush",
        });
    }
}
