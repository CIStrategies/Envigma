namespace EnvKeeper.Core;

/// <summary>Rules for the name of a user environment variable.</summary>
public static class VariableName
{
    public const int MaxLength = 255;

    /// <summary>Returns why <paramref name="name"/> can't be used as a variable name, or null when it can.</summary>
    public static string? Problem(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Enter a name.";
        if (name.Length > MaxLength)
            return $"Use at most {MaxLength} characters.";
        if (name.Contains('='))
            return "A name can't contain '='.";
        if (name.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            return "A name can't contain spaces.";
        return null;
    }
}

/// <summary>Rules for the value of a user environment variable.</summary>
public static class VariableValue
{
    /// <summary>Windows limits a whole variable (name, '=' and value) to 32,767 characters.</summary>
    public const int MaxLength = 32_000;

    /// <summary>Returns why <paramref name="value"/> can't be stored, or null when it can.</summary>
    public static string? Problem(string? value)
    {
        // An empty value would delete the variable instead of setting it.
        if (string.IsNullOrEmpty(value))
            return "Enter a value.";
        if (value.Length > MaxLength)
            return $"Use at most {MaxLength:N0} characters.";
        if (value.Contains('\0'))
            return "A value can't contain a null character.";
        return null;
    }
}

/// <summary>User variables that Windows or OneDrive manage themselves; hidden unless asked for.</summary>
public static class WindowsVariables
{
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "Path", "TEMP", "TMP",
    };

    public static bool Contains(string name)
        => Names.Contains(name) || name.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase);
}
