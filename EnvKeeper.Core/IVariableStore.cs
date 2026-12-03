namespace EnvKeeper.Core;

/// <summary>
/// Where the variables live. Every call reads or writes the store directly: nothing is cached, so the
/// answer is always what programs started from now on will see.
/// </summary>
public interface IVariableStore
{
    /// <summary>The names of all variables, in the casing they were stored with.</summary>
    IReadOnlyList<string> GetNames();

    /// <summary>The variable's value, or null when it doesn't exist. Names ignore case.</summary>
    string? GetValue(string name);

    /// <summary>Creates the variable or replaces its value.</summary>
    void SetValue(string name, string value);

    /// <summary>Deletes the variable; false when it didn't exist.</summary>
    bool Delete(string name);
}
