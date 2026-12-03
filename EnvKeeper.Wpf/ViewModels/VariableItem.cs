using System.Globalization;
using EnvKeeper.Core;
using EnvKeeper.Wpf.Mvvm;

namespace EnvKeeper.Wpf.ViewModels;

/// <summary>One variable in the list. Holds no value: only its length and fingerprint.</summary>
public sealed class VariableItem(VariableSummary summary) : ObservableObject
{
    public VariableSummary Summary { get; } = summary;

    public string Name => Summary.Name;

    public bool IsSet => Summary.IsSet;

    public bool IsWindowsVariable => Summary.IsWindowsVariable;

    public string UsedIn { get; private set; } = summary.UsedIn;

    public string Notes { get; private set; } = summary.Notes;

    public string? Fingerprint => Summary.Fingerprint;

    /// <summary>The second line in the list.</summary>
    public string ListLine => !IsSet ? "Not set on this computer"
        : UsedIn.Length > 0 ? UsedIn.Split('\n')[0].Trim()
        : IsWindowsVariable ? "Managed by Windows"
        : "Where it's used isn't noted yet";

    public bool ListLineIsNote => IsSet && UsedIn.Length > 0;

    public bool HasSharedValue => Summary.SameValueAs.Count > 0;

    public string ValueFacts => IsSet
        ? $"{Summary.Length} characters · fingerprint {Summary.Fingerprint}"
        : "No value on this computer";

    public string SharedValueText => HasSharedValue
        ? $"Same value as {string.Join(", ", Summary.SameValueAs)}. A new value here leaves the old one in {(Summary.SameValueAs.Count == 1 ? "that variable" : "those variables")}."
        : "";

    public string DatesText
    {
        get
        {
            if (Summary.Created is null)
                return IsSet ? "Made outside EnvKeeper" : "";

            var created = $"Added {Format(Summary.Created.Value)}";
            return Summary.ValueChanged is { } changed && changed - Summary.Created.Value > TimeSpan.FromMinutes(1)
                ? $"{created} · value changed {Format(changed)}"
                : created;
        }
    }

    /// <summary>Shows saved notes without reading the list again.</summary>
    public void ApplyNotes(string usedIn, string notes)
    {
        UsedIn = usedIn;
        Notes = notes;
        OnPropertyChanged(nameof(UsedIn));
        OnPropertyChanged(nameof(Notes));
        OnPropertyChanged(nameof(ListLine));
        OnPropertyChanged(nameof(ListLineIsNote));
    }

    private static string Format(DateTimeOffset time)
        => time.ToLocalTime().ToString("d MMM yyyy, HH:mm", CultureInfo.CurrentCulture);
}
