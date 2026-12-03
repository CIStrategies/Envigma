using System.IO;
using System.Windows;
using Envigma.Core;
using Envigma.Wpf.Controls;
using Envigma.Wpf.Services;
using Microsoft.Win32;

namespace Envigma.Wpf.Views;

/// <summary>Writes chosen variables to a passphrase-encrypted export file.</summary>
public partial class ExportWindow : Window
{
    private readonly VariableManager _manager;
    private readonly ClipboardGuard _clipboard;
    private readonly List<Choice> _choices;

    public ExportWindow(VariableManager manager, ClipboardGuard clipboard, IEnumerable<string> names, string chosen)
    {
        InitializeComponent();
        _manager = manager;
        _clipboard = clipboard;
        _choices = names.Select(name => new Choice(name) { IsChosen = string.Equals(name, chosen, StringComparison.OrdinalIgnoreCase) }).ToList();
        VariableChoices.ItemsSource = _choices;
        PassphraseBox.Text = PassphraseGenerator.Generate();

        // The passphrase is on screen the whole time: keep the window out of screen sharing.
        CaptureGuard.ExcludeWhileOpen(this);
    }

    public string? ExportedPath { get; private set; }

    public int ExportedCount { get; private set; }

    private void NewPassphrase_Click(object sender, RoutedEventArgs e) => PassphraseBox.Text = PassphraseGenerator.Generate();

    private void CopyPassphrase_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _clipboard.CopySecret(PassphraseBox.Text.Trim());
            Feedback.Play(CopyIdle, CopyDone, holdSeconds: 1.5);
        }
        catch (Exception ex)
        {
            ShowError($"Couldn't copy: {ex.Message}");
        }
    }

    private void Passphrase_Changed(object sender, RoutedEventArgs e) => Validate();

    private void Choice_Click(object sender, RoutedEventArgs e) => Validate();

    private void Validate()
    {
        ErrorText.Visibility = Visibility.Collapsed;
        var problem = ExportFile.PassphraseProblem(PassphraseBox.Text);
        PassphraseHint.Text = problem ?? "Easy to read out. Case, spaces and dashes don't matter when your colleague types it.";
        PassphraseHint.Foreground = (System.Windows.Media.Brush)FindResource(problem is null ? "TextSecondaryBrush" : "WarningBrush");
        SaveButton.IsEnabled = problem is null && _choices.Any(choice => choice.IsChosen);
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var names = _choices.Where(choice => choice.IsChosen).Select(choice => choice.Name).ToList();
        var passphrase = PassphraseBox.Text;
        if (names.Count == 0 || ExportFile.PassphraseProblem(passphrase) is not null)
            return;

        var dialog = new SaveFileDialog
        {
            Title = "Save the export file",
            FileName = (names.Count == 1 ? names[0] : $"Envigma-{DateTime.Now:yyyy-MM-dd}") + ExportFile.Extension,
            DefaultExt = ExportFile.Extension,
            Filter = $"Envigma exports (*{ExportFile.Extension})|*{ExportFile.Extension}",
        };
        if (dialog.ShowDialog(this) != true)
            return;

        SaveButton.IsEnabled = false;
        SaveButton.Content = "Encrypting…";
        try
        {
            var content = _manager.Export(names);
            var file = await Task.Run(() => ExportFile.Write(content, passphrase));
            await File.WriteAllBytesAsync(dialog.FileName, file);
            ExportedPath = dialog.FileName;
            ExportedCount = names.Count;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            ShowError($"Couldn't export: {ex.Message}");
            SaveButton.Content = "Save file…";
            SaveButton.IsEnabled = true;
        }
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private sealed class Choice(string name)
    {
        public string Name { get; } = name;

        public bool IsChosen { get; set; }
    }
}
