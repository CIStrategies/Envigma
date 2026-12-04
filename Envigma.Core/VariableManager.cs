namespace Envigma.Core;

/// <summary>A variable as the list shows it: never the value, only its length and fingerprint.</summary>
public sealed record VariableSummary(
    string Name,
    bool IsSet,
    int Length,
    string? Fingerprint,
    IReadOnlyList<string> SameValueAs,
    bool IsWindowsVariable,
    string UsedIn,
    string Notes,
    DateTimeOffset? Created,
    DateTimeOffset? ValueChanged);

public enum ImportState
{
    /// <summary>The variable doesn't exist here yet.</summary>
    New,

    /// <summary>It exists here with the same value: nothing to do.</summary>
    Same,

    /// <summary>It exists here with another value: importing replaces it.</summary>
    Different,
}

/// <summary>One variable of an export file, compared with this computer.</summary>
public sealed record ImportItem(ExportedVariable Variable, ImportState State, string FileFingerprint, string? CurrentFingerprint);

/// <summary>The variables together with their notes: what the window works with.</summary>
public sealed class VariableManager(IVariableStore store, VariableCatalog catalog)
{
    public IVariableStore Store { get; } = store;

    public VariableCatalog Catalog { get; } = catalog;

    /// <summary>
    /// All variables, plus the noted ones that don't exist on this computer (IsSet false), by name.
    /// Reads every value to measure and compare it, and keeps none of them.
    /// </summary>
    public IReadOnlyList<VariableSummary> Summaries()
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in Store.GetNames())
        {
            if (Store.GetValue(name) is { } value)
                values[name] = value;
        }

        // Shared values among the variables you made yourself (TEMP and TMP always share theirs).
        var sameValue = values
            .Where(pair => !WindowsVariables.Contains(pair.Key))
            .GroupBy(pair => pair.Value, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .SelectMany(group => group.Select(pair => (pair.Key, Others: group.Select(p => p.Key).Where(n => n != pair.Key).ToList())))
            .ToDictionary(item => item.Key, item => (IReadOnlyList<string>)item.Others, StringComparer.OrdinalIgnoreCase);

        var summaries = values.Select(pair =>
        {
            var details = Catalog.Find(pair.Key);
            return new VariableSummary(
                pair.Key, true, pair.Value.Length, Fingerprint.Of(pair.Value),
                sameValue.GetValueOrDefault(pair.Key) ?? [],
                WindowsVariables.Contains(pair.Key),
                details?.UsedIn ?? "", details?.Notes ?? "", details?.Created, details?.ValueChanged);
        }).ToList();

        summaries.AddRange(Catalog.Entries
            .Where(details => !values.ContainsKey(details.Name))
            .Select(details => new VariableSummary(
                details.Name, false, 0, null, [], WindowsVariables.Contains(details.Name),
                details.UsedIn, details.Notes, details.Created, details.ValueChanged)));

        values.Clear();
        return summaries.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Creates the variable or replaces its value, and notes when.</summary>
    public void SetValue(string name, string value, string? usedIn = null, string? notes = null)
    {
        Store.SetValue(name, value);

        var now = DateTimeOffset.Now;
        var details = Catalog.GetOrAdd(name);
        details.Created ??= now;
        details.ValueChanged = now;
        if (usedIn is not null)
            details.UsedIn = usedIn.Trim();
        if (notes is not null)
            details.Notes = notes.Trim();
        Catalog.Save();
    }

    public void SaveDetails(string name, string usedIn, string notes)
    {
        var details = Catalog.GetOrAdd(name);
        details.UsedIn = usedIn.Trim();
        details.Notes = notes.Trim();
        Catalog.Save();
    }

    /// <summary>Deletes the variable and forgets its notes.</summary>
    public void Delete(string name)
    {
        Store.Delete(name);
        Forget(name);
    }

    /// <summary>Forgets the notes on a variable that doesn't exist (any more).</summary>
    public void Forget(string name)
    {
        if (Catalog.Remove(name))
            Catalog.Save();
    }

    /// <summary>
    /// Returns why <paramref name="source"/> can't be copied to <paramref name="target"/>, or null when it can.
    /// </summary>
    public string? CopyProblem(string source, string target)
    {
        if (VariableName.Problem(target) is { } problem)
            return problem;
        if (string.Equals(source, target, StringComparison.Ordinal))
            return "That's the current name.";
        if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
            return "Windows treats names that differ only in upper and lower case as the same variable.";
        if (Store.GetValue(target) is not null)
            return $"{target} exists already.";
        return null;
    }

    /// <summary>
    /// Copies a variable's value, "used in" and notes to a new name. With <paramref name="deleteSource"/> the
    /// original goes afterwards: a rename. The new variable is written first, so a failure never loses the value.
    /// Notes the new name already had (noted but not set) are kept; the copied ones only fill gaps.
    /// </summary>
    public void CopyTo(string source, string target, bool deleteSource = false)
    {
        if (CopyProblem(source, target) is { } problem)
            throw new InvalidOperationException(problem);
        var value = Store.GetValue(source) ?? throw new InvalidOperationException($"{source} doesn't exist any more.");

        var from = Catalog.Find(source);
        var existing = Catalog.Find(target);
        SetValue(
            target,
            value,
            string.IsNullOrWhiteSpace(existing?.UsedIn) ? from?.UsedIn ?? "" : null,
            string.IsNullOrWhiteSpace(existing?.Notes) ? from?.Notes ?? "" : null);

        if (deleteSource)
            Delete(source);
    }

    public ExportContent Export(IEnumerable<string> names)
    {
        var variables = names.Select(name =>
        {
            var value = Store.GetValue(name) ?? throw new InvalidOperationException($"{name} doesn't exist any more.");
            var details = Catalog.Find(name);
            return new ExportedVariable(name, value, details?.UsedIn ?? "", details?.Notes ?? "");
        }).ToList();

        return new ExportContent($"{Environment.UserName} on {Environment.MachineName}", DateTimeOffset.Now, variables);
    }

    /// <summary>Compares each variable of an export file with this computer.</summary>
    public IReadOnlyList<ImportItem> CompareImport(ExportContent content)
        => content.Variables.Select(variable =>
        {
            var current = Store.GetValue(variable.Name);
            var state = current is null ? ImportState.New
                : string.Equals(current, variable.Value, StringComparison.Ordinal) ? ImportState.Same
                : ImportState.Different;
            return new ImportItem(variable, state, Fingerprint.Of(variable.Value), current is null ? null : Fingerprint.Of(current));
        }).ToList();

    /// <summary>
    /// Sets an imported variable. The file's "used in" and notes fill in only what this computer hasn't noted,
    /// so your own notes are never replaced.
    /// </summary>
    public void Import(ExportedVariable variable)
    {
        var details = Catalog.Find(variable.Name);
        SetValue(
            variable.Name,
            variable.Value,
            string.IsNullOrWhiteSpace(details?.UsedIn) ? variable.UsedIn : null,
            string.IsNullOrWhiteSpace(details?.Notes) ? variable.Notes : null);
    }
}
