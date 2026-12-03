using Envigma.Core;
using Microsoft.Win32;

namespace Envigma.Tests;

/// <summary>Runs against a throw-away key under HKCU\Software, never the real HKCU\Environment.</summary>
public sealed class RegistryVariableStoreTests : IDisposable
{
    private const string ParentPath = @"Software\Envigma.Tests";
    private readonly string _keyPath = $@"{ParentPath}\{Guid.NewGuid():N}";
    private readonly RegistryVariableStore _store;

    public RegistryVariableStoreTests()
    {
        _store = new RegistryVariableStore(_keyPath, announceChanges: false);
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_keyPath, throwOnMissingSubKey: false);

        // Leave nothing behind: the parent key goes too once no test uses it.
        using var parent = Registry.CurrentUser.OpenSubKey(ParentPath);
        if (parent is { SubKeyCount: 0, ValueCount: 0 })
            Registry.CurrentUser.DeleteSubKey(ParentPath, throwOnMissingSubKey: false);
    }

    [Fact]
    public void A_missing_key_has_no_variables()
    {
        Assert.Empty(_store.GetNames());
        Assert.Null(_store.GetValue("ANY"));
        Assert.False(_store.Delete("ANY"));
    }

    [Fact]
    public void A_variable_can_be_set_read_changed_and_deleted()
    {
        _store.SetValue("APP_TOKEN", "first");
        Assert.Equal("first", _store.GetValue("APP_TOKEN"));

        _store.SetValue("APP_TOKEN", "second");
        Assert.Equal("second", _store.GetValue("APP_TOKEN"));

        Assert.True(_store.Delete("APP_TOKEN"));
        Assert.Null(_store.GetValue("APP_TOKEN"));
        Assert.Empty(_store.GetNames());
    }

    [Fact]
    public void Names_ignore_case_and_keep_their_casing()
    {
        _store.SetValue("App_Token", "x");

        Assert.Equal("x", _store.GetValue("APP_TOKEN"));
        _store.SetValue("APP_TOKEN", "y");
        Assert.Equal(["App_Token"], _store.GetNames());
        Assert.Equal("y", _store.GetValue("app_token"));
    }

    [Fact]
    public void Names_come_sorted()
    {
        _store.SetValue("b", "1");
        _store.SetValue("C", "1");
        _store.SetValue("a", "1");

        Assert.Equal(["a", "b", "C"], _store.GetNames());
    }

    [Fact]
    public void A_new_value_with_percent_signs_is_stored_as_plain_text()
    {
        _store.SetValue("SECRET", "ab%USERNAME%cd");

        using var key = Registry.CurrentUser.OpenSubKey(_keyPath)!;
        Assert.Equal(RegistryValueKind.String, key.GetValueKind("SECRET"));
        Assert.Equal("ab%USERNAME%cd", _store.GetValue("SECRET"));
    }

    [Fact]
    public void An_expandable_value_stays_expandable_and_is_shown_unexpanded()
    {
        using (var key = Registry.CurrentUser.CreateSubKey(_keyPath))
            key.SetValue("TOOLS", @"%USERPROFILE%\tools", RegistryValueKind.ExpandString);

        Assert.Equal(@"%USERPROFILE%\tools", _store.GetValue("TOOLS"));
        _store.SetValue("TOOLS", @"%USERPROFILE%\bin");

        using var after = Registry.CurrentUser.OpenSubKey(_keyPath)!;
        Assert.Equal(RegistryValueKind.ExpandString, after.GetValueKind("TOOLS"));
        Assert.Equal(@"%USERPROFILE%\bin", _store.GetValue("TOOLS"));
    }

    [Theory]
    [InlineData("", "x")]
    [InlineData("A=B", "x")]
    [InlineData("NAME", "")]
    public void Bad_names_and_values_are_refused(string name, string value)
    {
        Assert.Throws<ArgumentException>(() => _store.SetValue(name, value));
        Assert.Empty(_store.GetNames());
    }
}
