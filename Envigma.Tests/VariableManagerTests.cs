using Envigma.Core;

namespace Envigma.Tests;

public sealed class VariableManagerTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "Envigma.Tests", Guid.NewGuid().ToString("N"));
    private readonly MemoryVariableStore _store = new();
    private readonly VariableManager _manager;

    public VariableManagerTests()
    {
        _manager = new VariableManager(_store, VariableCatalog.Load(CatalogPath, out _));
    }

    private string CatalogPath => Path.Combine(_folder, "variables.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);

        // Leave nothing behind: the parent folder goes too once no test uses it.
        var parent = Path.GetDirectoryName(_folder)!;
        if (Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
            Directory.Delete(parent);
    }

    [Fact]
    public void Setting_a_value_notes_where_it_is_used_and_when()
    {
        _manager.SetValue("APP_TOKEN", "secret", " Demo server ", "notes");

        Assert.Equal("secret", _store.GetValue("APP_TOKEN"));
        var details = Reload().Find("app_token")!;
        Assert.Equal("Demo server", details.UsedIn);
        Assert.Equal("notes", details.Notes);
        Assert.NotNull(details.Created);
        Assert.Equal(details.Created, details.ValueChanged);
    }

    [Fact]
    public void A_new_value_keeps_the_notes_and_the_created_date()
    {
        _manager.SetValue("APP_TOKEN", "one", "Demo", "n");
        var created = _manager.Catalog.Find("APP_TOKEN")!.Created;

        _manager.SetValue("APP_TOKEN", "two");

        var details = Reload().Find("APP_TOKEN")!;
        Assert.Equal("Demo", details.UsedIn);
        Assert.Equal("n", details.Notes);
        Assert.Equal(created, details.Created);
        Assert.Equal("two", _store.GetValue("APP_TOKEN"));
    }

    [Fact]
    public void The_catalog_file_holds_no_values()
    {
        _manager.SetValue("APP_TOKEN", "very-secret-value", "Demo", "");

        Assert.DoesNotContain("very-secret-value", File.ReadAllText(CatalogPath));
    }

    [Fact]
    public void Summaries_show_length_fingerprint_and_notes_but_no_value()
    {
        _store.SetValue("MADE_ELSEWHERE", "abc");
        _manager.SetValue("APP_TOKEN", "secret", "Demo", "");

        var summaries = _manager.Summaries();

        Assert.Equal(["APP_TOKEN", "MADE_ELSEWHERE"], summaries.Select(s => s.Name));
        var elsewhere = summaries[1];
        Assert.True(elsewhere.IsSet);
        Assert.Equal(3, elsewhere.Length);
        Assert.Equal("BA7816BF", elsewhere.Fingerprint);
        Assert.Equal("", elsewhere.UsedIn);
        Assert.Null(elsewhere.Created);
        Assert.Equal("Demo", summaries[0].UsedIn);
    }

    [Fact]
    public void Noted_variables_missing_on_this_computer_are_listed_as_not_set()
    {
        _manager.SaveDetails("NEEDED_HERE", "Payroll deploy", "");

        var missing = Assert.Single(_manager.Summaries());

        Assert.Equal("NEEDED_HERE", missing.Name);
        Assert.False(missing.IsSet);
        Assert.Null(missing.Fingerprint);
        Assert.Equal("Payroll deploy", missing.UsedIn);
    }

    [Fact]
    public void Shared_values_are_pointed_out_except_among_Windows_variables()
    {
        _store.SetValue("PAYROLL_TOKEN", "same");
        _store.SetValue("PILOT_TOKEN", "same");
        _store.SetValue("OTHER", "different");
        _store.SetValue("TEMP", @"C:\Temp");
        _store.SetValue("TMP", @"C:\Temp");

        var summaries = _manager.Summaries().ToDictionary(s => s.Name);

        Assert.Equal(["PILOT_TOKEN"], summaries["PAYROLL_TOKEN"].SameValueAs);
        Assert.Equal(["PAYROLL_TOKEN"], summaries["PILOT_TOKEN"].SameValueAs);
        Assert.Empty(summaries["OTHER"].SameValueAs);
        Assert.Empty(summaries["TEMP"].SameValueAs);
        Assert.True(summaries["TEMP"].IsWindowsVariable);
    }

    [Fact]
    public void Deleting_removes_the_value_and_the_notes()
    {
        _manager.SetValue("APP_TOKEN", "x", "Demo", "");

        _manager.Delete("APP_TOKEN");

        Assert.Null(_store.GetValue("APP_TOKEN"));
        Assert.Null(Reload().Find("APP_TOKEN"));
        Assert.Empty(_manager.Summaries());
    }

    [Fact]
    public void Import_compares_with_this_computer()
    {
        _store.SetValue("SAME", "1");
        _store.SetValue("CHANGED", "old");
        var content = new ExportContent("someone", DateTimeOffset.Now,
        [
            new ExportedVariable("NEW", "n", "", ""),
            new ExportedVariable("SAME", "1", "", ""),
            new ExportedVariable("CHANGED", "new", "", ""),
        ]);

        var items = _manager.CompareImport(content).ToDictionary(i => i.Variable.Name);

        Assert.Equal(ImportState.New, items["NEW"].State);
        Assert.Null(items["NEW"].CurrentFingerprint);
        Assert.Equal(ImportState.Same, items["SAME"].State);
        Assert.Equal(ImportState.Different, items["CHANGED"].State);
        Assert.Equal(Fingerprint.Of("old"), items["CHANGED"].CurrentFingerprint);
        Assert.Equal(Fingerprint.Of("new"), items["CHANGED"].FileFingerprint);
    }

    [Fact]
    public void Import_fills_in_notes_but_never_replaces_your_own()
    {
        _manager.SetValue("MINE", "old", "My note on where", "");

        _manager.Import(new ExportedVariable("MINE", "new", "Their where", "Their notes"));
        _manager.Import(new ExportedVariable("THEIRS", "v", "Their where", "Their notes"));

        var catalog = Reload();
        Assert.Equal("new", _store.GetValue("MINE"));
        Assert.Equal("My note on where", catalog.Find("MINE")!.UsedIn);
        Assert.Equal("Their notes", catalog.Find("MINE")!.Notes);
        Assert.Equal("Their where", catalog.Find("THEIRS")!.UsedIn);
        Assert.Equal("v", _store.GetValue("THEIRS"));
    }

    [Fact]
    public void Export_takes_the_values_and_notes()
    {
        _manager.SetValue("A", "1", "Demo", "n");

        var content = _manager.Export(["A"]);

        Assert.Equal([new ExportedVariable("A", "1", "Demo", "n")], content.Variables);
        Assert.Contains(Environment.MachineName, content.From);
    }

    [Fact]
    public void A_copy_gets_the_value_and_notes_and_the_original_stays()
    {
        _manager.SetValue("APP_TOKEN", "secret", "Demo", "Rotate yearly");

        _manager.CopyTo("APP_TOKEN", "APP_TOKEN_TEST2");

        var catalog = Reload();
        Assert.Equal("secret", _store.GetValue("APP_TOKEN"));
        Assert.Equal("secret", _store.GetValue("APP_TOKEN_TEST2"));
        Assert.Equal("Demo", catalog.Find("APP_TOKEN_TEST2")!.UsedIn);
        Assert.Equal("Rotate yearly", catalog.Find("APP_TOKEN_TEST2")!.Notes);
        Assert.NotNull(catalog.Find("APP_TOKEN_TEST2")!.Created);
        Assert.Equal("Demo", catalog.Find("APP_TOKEN")!.UsedIn);
    }

    [Fact]
    public void A_copy_that_deletes_the_original_is_a_rename()
    {
        _manager.SetValue("OLD_NAME", "secret", "Demo", "n");

        _manager.CopyTo("OLD_NAME", "NEW_NAME", deleteSource: true);

        var catalog = Reload();
        Assert.Null(_store.GetValue("OLD_NAME"));
        Assert.Null(catalog.Find("OLD_NAME"));
        Assert.Equal("secret", _store.GetValue("NEW_NAME"));
        Assert.Equal("Demo", catalog.Find("NEW_NAME")!.UsedIn);
        Assert.Equal(["NEW_NAME"], _manager.Summaries().Select(s => s.Name));
    }

    [Fact]
    public void A_variable_made_elsewhere_can_be_copied()
    {
        _store.SetValue("MADE_ELSEWHERE", "v");

        _manager.CopyTo("MADE_ELSEWHERE", "COPY");

        Assert.Equal("v", _store.GetValue("COPY"));
        Assert.Equal("", Reload().Find("COPY")!.UsedIn);
    }

    [Fact]
    public void Copying_onto_a_noted_name_keeps_its_own_notes()
    {
        _manager.SetValue("SOURCE", "v", "Source where", "Source notes");
        _manager.SaveDetails("TARGET", "Target where", "");

        _manager.CopyTo("SOURCE", "TARGET");

        var target = Reload().Find("TARGET")!;
        Assert.Equal("Target where", target.UsedIn);
        Assert.Equal("Source notes", target.Notes);
        Assert.Equal("v", _store.GetValue("TARGET"));
    }

    [Theory]
    [InlineData("APP_TOKEN", "That's the current name.")]
    [InlineData("app_token", "differ only in upper and lower case")]
    [InlineData("OTHER", "OTHER exists already.")]
    [InlineData("BAD NAME", "spaces")]
    [InlineData("", "Enter a name.")]
    public void A_copy_needs_a_new_free_name(string target, string reason)
    {
        _manager.SetValue("APP_TOKEN", "secret", "Demo", "");
        _store.SetValue("OTHER", "other");

        Assert.Contains(reason, _manager.CopyProblem("APP_TOKEN", target));
        var error = Assert.Throws<InvalidOperationException>(() => _manager.CopyTo("APP_TOKEN", target, deleteSource: true));
        Assert.Contains(reason, error.Message);
        Assert.Equal("secret", _store.GetValue("APP_TOKEN"));
        Assert.Equal("other", _store.GetValue("OTHER"));
    }

    [Fact]
    public void A_vanished_original_cannot_be_copied()
    {
        var error = Assert.Throws<InvalidOperationException>(() => _manager.CopyTo("GONE", "NEW"));

        Assert.Contains("doesn't exist", error.Message);
        Assert.Null(_store.GetValue("NEW"));
    }

    [Fact]
    public void An_unreadable_catalog_is_kept_aside_not_lost()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(CatalogPath, "{ this is not json");

        var catalog = VariableCatalog.Load(CatalogPath, out var problem);

        Assert.Empty(catalog.Entries);
        Assert.NotNull(problem);
        Assert.False(File.Exists(CatalogPath));
        Assert.Single(Directory.GetFiles(_folder, "variables.json.unreadable-*"));
    }

    private VariableCatalog Reload()
    {
        var catalog = VariableCatalog.Load(CatalogPath, out var problem);
        Assert.Null(problem);
        return catalog;
    }

    private sealed class MemoryVariableStore : IVariableStore
    {
        private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<string> GetNames() => _values.Keys.Order(StringComparer.OrdinalIgnoreCase).ToList();

        public string? GetValue(string name) => _values.GetValueOrDefault(name);

        public void SetValue(string name, string value) => _values[name] = value;

        public bool Delete(string name) => _values.Remove(name);
    }
}
