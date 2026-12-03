using System.Windows;
using System.Windows.Threading;
using EnvKeeper.Core;
using EnvKeeper.Wpf.Services;
using EnvKeeper.Wpf.ViewModels;

namespace EnvKeeper.Wpf.Views;

/// <summary>Adds a variable, or gives an existing one a new value: typed, pasted or generated.</summary>
public partial class ValueWindow : Window
{
    private readonly VariableManager _manager;
    private readonly bool _isNew;
    private readonly string? _fixedName;
    private bool _valueShown;
    private bool _syncing;

    private ValueWindow(VariableManager manager, bool isNew, string? name)
    {
        InitializeComponent();
        _manager = manager;
        _isNew = isNew;
        _fixedName = isNew ? null : name;
        FormatBox.ItemsSource = FormatOption.All;
        FormatBox.SelectedIndex = 0;
    }

    /// <summary>The name the value was saved under, once saved.</summary>
    public string? SavedName { get; private set; }

    /// <summary>Set when the user chose to look at an existing variable instead of adding it again.</summary>
    public string? ShowExistingName { get; private set; }

    public static ValueWindow ForNew(VariableManager manager, string? name)
    {
        var window = new ValueWindow(manager, isNew: true, name);
        window.Bar.Title = "Add variable";
        window.Heading.Text = "Add a variable";
        window.Intro.Text = "It becomes one of your Windows user variables, like one set with setx. Programs you start afterwards can read it.";
        window.NameBox.Text = name ?? "";
        window.Loaded += (_, _) => window.FocusFirst(name is null ? window.NameBox : window.HiddenValueBox);
        window.Validate();
        return window;
    }

    public static ValueWindow ForChange(VariableManager manager, VariableItem item)
    {
        var window = new ValueWindow(manager, isNew: false, item.Name);
        window.Bar.Title = item.IsSet ? "Change value" : "Set value";
        window.Heading.Text = item.IsSet ? $"New value for {item.Name}" : $"Set {item.Name}";
        window.Intro.Text = item.IsSet
            ? "The old value is replaced and can't be brought back unless you have it somewhere else."
            : "Creates the variable on this computer.";
        window.NamePanel.Visibility = Visibility.Collapsed;
        window.DetailsPanel.Visibility = Visibility.Collapsed;

        if (item.IsSet && item.UsedIn.Length > 0)
        {
            window.ReminderText.Text = $"Wherever the old value is used, it has to change too: {item.UsedIn}";
            window.ReminderPanel.Visibility = Visibility.Visible;
        }

        // Offer a new secret in the same shape as the current one.
        if (item.IsSet && manager.Store.GetValue(item.Name) is { } current)
            window.FormatBox.SelectedItem = FormatOption.Like(current);

        window.Loaded += (_, _) => window.FocusFirst(window.HiddenValueBox);
        window.Validate();
        return window;
    }

    private string EnteredName => _fixedName ?? NameBox.Text.Trim();

    private string EnteredValue => _valueShown ? ShownValueBox.Text : HiddenValueBox.Password;

    private void FocusFirst(UIElement element)
        => Dispatcher.BeginInvoke(() => element.Focus(), DispatcherPriority.Input);

    private void Generate_Click(object sender, RoutedEventArgs e)
    {
        var format = ((FormatOption)FormatBox.SelectedItem).Format;
        SetValue(SecretGenerator.Generate(format));
    }

    private void Eye_Click(object sender, RoutedEventArgs e)
    {
        var value = EnteredValue;
        _valueShown = !_valueShown;
        SetValue(value);
        ShownValueBox.Visibility = _valueShown ? Visibility.Visible : Visibility.Collapsed;
        HiddenValueBox.Visibility = _valueShown ? Visibility.Collapsed : Visibility.Visible;
        EyeButton.Content = _valueShown ? "" : "";
        EyeButton.ToolTip = _valueShown ? "Hide the value" : "Show the value";
        CaptureGuard.Exclude(this, _valueShown);
    }

    private void SetValue(string value)
    {
        _syncing = true;
        HiddenValueBox.Password = value;
        ShownValueBox.Text = value;
        _syncing = false;
        Validate();
    }

    private void Input_Changed(object sender, RoutedEventArgs e)
    {
        if (!_syncing)
            Validate();
    }

    private void Validate()
    {
        var nameOk = true;
        if (_isNew)
        {
            var name = EnteredName;
            var problem = name.Length == 0 ? null : VariableName.Problem(name);
            var exists = problem is null && name.Length > 0 && _manager.Store.GetValue(name) is not null;
            nameOk = name.Length > 0 && problem is null && !exists;

            NameHint.Text = problem
                            ?? (exists ? $"{name} exists already." : "Letters, digits and underscores, e.g. APP_DEPLOY_TOKEN_DEMO");
            NameHint.Foreground = (System.Windows.Media.Brush)FindResource(
                problem is not null || exists ? "WarningBrush" : "TextSecondaryBrush");
            ShowExistingButton.Visibility = exists ? Visibility.Visible : Visibility.Collapsed;
        }

        var value = EnteredValue;
        var valueProblem = value.Length == 0 ? null : VariableValue.Problem(value);
        var spaced = value.Length > 0 && value.Trim().Length != value.Length;
        ValueHint.Text = value.Length == 0
            ? "Paste or type it, or generate one."
            : valueProblem
              ?? $"{value.Length} characters · fingerprint {Fingerprint.Of(value)}"
              + (spaced ? " · starts or ends with a space; usually a copy mistake" : "");
        ValueHint.Foreground = (System.Windows.Media.Brush)FindResource(
            valueProblem is not null || spaced ? "WarningBrush" : "TextSecondaryBrush");

        SaveButton.IsEnabled = nameOk && value.Length > 0 && valueProblem is null;
    }

    private void ShowExisting_Click(object sender, RoutedEventArgs e)
    {
        ShowExistingName = EnteredName;
        DialogResult = false;
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = EnteredName;
        var value = EnteredValue;
        string? usedIn = _isNew ? UsedInBox.Text : null;
        string? notes = _isNew ? NotesBox.Text : null;

        SaveButton.IsEnabled = false;
        SaveButton.Content = "Saving…";
        ErrorText.Visibility = Visibility.Collapsed;
        try
        {
            // Off the UI thread: registry and notes file.
            await Task.Run(() => _manager.SetValue(name, value, usedIn, notes));
            SavedName = name;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            ErrorText.Text = $"Couldn't save: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
            SaveButton.Content = "Save";
            Validate();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        HiddenValueBox.Clear();
        ShownValueBox.Clear();
        base.OnClosed(e);
    }

    /// <summary>A choice in the "New secret" list.</summary>
    private sealed record FormatOption(SecretFormat Format, string Label)
    {
        public static readonly IReadOnlyList<FormatOption> All =
        [
            new(SecretFormat.Base64, "Base64 · 44 characters"),
            new(SecretFormat.Base64Url, "Base64url · 43, no + / ="),
            new(SecretFormat.Hex, "Hex · 64 characters"),
        ];

        /// <summary>The format that matches an existing value, so a new secret looks like the old one.</summary>
        public static FormatOption Like(string value)
        {
            if (value.Length == 64 && value.All(Uri.IsHexDigit))
                return All[2];
            if (value.Length == 43 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
                return All[1];
            return All[0];
        }

        public override string ToString() => Label;
    }
}
