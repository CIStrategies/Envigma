using System.Text.Json;
using System.Text.Json.Serialization;

namespace EnvKeeper.Core;

/// <summary>What EnvKeeper knows about a variable besides its value. Never holds the value.</summary>
public sealed class VariableDetails
{
    public required string Name { get; set; }

    /// <summary>Where the value is used: projects, installations, servers.</summary>
    public string UsedIn { get; set; } = "";

    public string Notes { get; set; } = "";

    /// <summary>When EnvKeeper first set a value; null for a variable made elsewhere.</summary>
    public DateTimeOffset? Created { get; set; }

    /// <summary>When EnvKeeper last set the value.</summary>
    public DateTimeOffset? ValueChanged { get; set; }

    internal bool IsEmpty => UsedIn.Length == 0 && Notes.Length == 0 && Created is null && ValueChanged is null;
}

/// <summary>
/// The notes on each variable ("used in", notes, dates), kept in a JSON file in the user's AppData.
/// The file holds no values, so it isn't secret.
/// </summary>
public sealed class VariableCatalog
{
    private const int FileVersion = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly Dictionary<string, VariableDetails> _entries = new(StringComparer.OrdinalIgnoreCase);

    private VariableCatalog(string path) => FilePath = path;

    public string FilePath { get; }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EnvKeeper", "variables.json");

    public IReadOnlyCollection<VariableDetails> Entries => _entries.Values;

    /// <summary>
    /// Reads the catalog. A file that can't be read is renamed to <c>*.unreadable-&lt;time&gt;</c> and an empty
    /// catalog is returned, with <paramref name="problem"/> saying so; nothing is lost.
    /// </summary>
    public static VariableCatalog Load(string path, out string? problem)
    {
        problem = null;
        var catalog = new VariableCatalog(path);
        if (!File.Exists(path))
            return catalog;

        try
        {
            var file = JsonSerializer.Deserialize<CatalogFile>(File.ReadAllBytes(path), Json)
                       ?? throw new JsonException("The file is empty.");
            foreach (var entry in file.Variables ?? [])
            {
                if (VariableName.Problem(entry.Name) is null)
                {
                    entry.UsedIn ??= "";
                    entry.Notes ??= "";
                    catalog._entries[entry.Name] = entry;
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            var keptAs = $"{path}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Move(path, keptAs);
            problem = $"The notes file could not be read ({ex.Message}). It was kept as {keptAs}; EnvKeeper starts with empty notes.";
        }

        return catalog;
    }

    public VariableDetails? Find(string name) => _entries.GetValueOrDefault(name);

    public VariableDetails GetOrAdd(string name)
    {
        if (!_entries.TryGetValue(name, out var details))
        {
            details = new VariableDetails { Name = name };
            _entries[name] = details;
        }

        return details;
    }

    public bool Remove(string name) => _entries.Remove(name);

    /// <summary>Writes the catalog: to a temporary file first, then over the old one, so a crash can't leave half a file.</summary>
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);

        var file = new CatalogFile
        {
            Version = FileVersion,
            Variables = _entries.Values
                .Where(entry => !entry.IsEmpty)
                .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .ToList(),
        };

        var temporary = FilePath + ".tmp";
        File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(file, Json));
        File.Move(temporary, FilePath, overwrite: true);
    }

    private sealed class CatalogFile
    {
        public int Version { get; set; }

        public List<VariableDetails>? Variables { get; set; }
    }
}
