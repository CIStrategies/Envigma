using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Envigma.Core;
using Envigma.Wpf.ViewModels;

namespace Envigma.Wpf.Views;

/// <summary>Copies a variable (value and notes) to a new name, and optionally deletes the old one: a rename.</summary>
public partial class CopyWindow : Window
{
    private const string NameAdvice = "Type the new name; the value never shows here.";

    private readonly VariableManager _manager;
    private readonly VariableItem _source;

    public CopyWindow(VariableManager manager, VariableItem source)
    {
        InitializeComponent();
        _manager = manager;
        _source = source;

        Heading.Text = $"Copy {source.Name}";
        DeleteSourceBox.Content = $"Delete {source.Name} afterwards (rename)";
        NameBox.Text = source.Name;

        // Start with the old name, caret at the end: adding "_TEST2" or changing a part is quick.
        Loaded += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            NameBox.Focus();
            NameBox.CaretIndex = NameBox.Text.Length;
        }, DispatcherPriority.Input);
        Validate();
    }

    /// <summary>The new name, once copied.</summary>
    public string? NewName { get; private set; }

    /// <summary>Whether the old variable was deleted (a rename).</summary>
    public bool Renamed { get; private set; }

    private string EnteredName => NameBox.Text.Trim();

    private bool DeleteSource => DeleteSourceBox.IsChecked == true;

    private void Name_Changed(object sender, RoutedEventArgs e) => Validate();

    private void DeleteSource_Changed(object sender, RoutedEventArgs e)
    {
        SaveButton.Content = DeleteSource ? "Rename" : "Copy";
        Heading.Text = DeleteSource ? $"Rename {_source.Name}" : $"Copy {_source.Name}";
        Validate();
    }

    private void Validate()
    {
        var name = EnteredName;
        var problem = name.Length == 0 ? null : _manager.CopyProblem(_source.Name, name);
        NameHint.Text = problem ?? NameAdvice;
        NameHint.Foreground = (Brush)FindResource(problem is null ? "TextSecondaryBrush" : "WarningBrush");
        SaveButton.IsEnabled = name.Length > 0 && problem is null;

        if (DeleteSource)
        {
            var newName = name.Length > 0 && problem is null ? name : "the new name";
            RenameWarningText.Text = _source.UsedIn.Length > 0
                ? $"Programs and scripts that read {_source.Name} won't find it any more. Switch them to {newName} where it's used: {_source.UsedIn}"
                : $"Programs and scripts that read {_source.Name} won't find it any more. Switch them to {newName}.";
        }

        RenameWarning.Visibility = DeleteSource ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = EnteredName;
        var deleteSource = DeleteSource;
        SaveButton.IsEnabled = false;
        ErrorText.Visibility = Visibility.Collapsed;
        try
        {
            await Task.Run(() => _manager.CopyTo(_source.Name, name, deleteSource));
            NewName = name;
            Renamed = deleteSource;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            ErrorText.Text = $"Couldn't {(deleteSource ? "rename" : "copy")}: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
            Validate();
        }
    }
}
