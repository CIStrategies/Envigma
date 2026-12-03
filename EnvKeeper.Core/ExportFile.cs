using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace EnvKeeper.Core;

/// <summary>One variable in an export file.</summary>
public sealed record ExportedVariable(string Name, string Value, string UsedIn, string Notes);

/// <summary>What an export file holds once it is decrypted.</summary>
public sealed record ExportContent(string From, DateTimeOffset ExportedAt, IReadOnlyList<ExportedVariable> Variables);

public enum ExportProblem
{
    /// <summary>The file isn't an EnvKeeper export at all.</summary>
    NotAnExport,

    /// <summary>A newer EnvKeeper wrote it.</summary>
    NewerVersion,

    /// <summary>The passphrase is wrong, or the encrypted part was changed after export.</summary>
    WrongPassphrase,

    /// <summary>The file is an export, but parts of it are missing or broken.</summary>
    Damaged,
}

public sealed class ExportFileException(ExportProblem problem, string message) : Exception(message)
{
    public ExportProblem Problem { get; } = problem;
}

/// <summary>
/// Export files: variables encrypted with a passphrase, to send to a colleague who imports them with EnvKeeper.
/// <para>
/// The file is JSON. Everything about the variables (names, values, notes) is in the encrypted part:
/// AES-256-GCM, with the key derived from the passphrase by PBKDF2-HMAC-SHA256 (600,000 rounds, 16-byte
/// random salt). The plain header (format, version, KDF, rounds, salt) is authenticated too, so changing
/// any of it makes the import fail.
/// </para>
/// </summary>
public static class ExportFile
{
    public const string Extension = ".envkeeper";
    public const string FormatName = "EnvKeeper export";
    public const int Version = 1;
    public const int MinimumPassphraseLength = 12;
    internal const string Kdf = "PBKDF2-HMAC-SHA256";
    internal const int DefaultIterations = 600_000;
    internal const int MinimumIterations = 100_000;
    internal const int MaximumIterations = 10_000_000;

    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int KeySize = 32;
    private const int MaxFileSize = 1024 * 1024;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static byte[] Write(ExportContent content, string passphrase) => Write(content, passphrase, DefaultIterations);

    internal static byte[] Write(ExportContent content, string passphrase, int iterations)
    {
        if (PassphraseProblem(passphrase) is { } problem)
            throw new ArgumentException(problem, nameof(passphrase));
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, MinimumIterations);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(iterations, MaximumIterations);
        if (content.Variables.Count == 0)
            throw new ArgumentException("Choose at least one variable.", nameof(content));

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var tag = new byte[TagSize];
        var plain = JsonSerializer.SerializeToUtf8Bytes(content, Json);
        var cipher = new byte[plain.Length];
        var key = DeriveKey(passphrase, salt, iterations);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, plain, cipher, tag, Header(Version, Kdf, iterations, salt));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plain);
        }

        var envelope = new Envelope
        {
            Format = FormatName,
            Version = Version,
            Kdf = Kdf,
            Iterations = iterations,
            Salt = Convert.ToBase64String(salt),
            Nonce = Convert.ToBase64String(nonce),
            Tag = Convert.ToBase64String(tag),
            Data = Convert.ToBase64String(cipher),
        };
        return JsonSerializer.SerializeToUtf8Bytes(envelope, Json);
    }

    public static ExportContent Read(byte[] file, string passphrase)
    {
        var envelope = ReadEnvelope(file);

        byte[] salt, nonce, tag, cipher;
        try
        {
            salt = Convert.FromBase64String(envelope.Salt!);
            nonce = Convert.FromBase64String(envelope.Nonce!);
            tag = Convert.FromBase64String(envelope.Tag!);
            cipher = Convert.FromBase64String(envelope.Data!);
        }
        catch (FormatException)
        {
            throw Damaged();
        }

        if (salt.Length != SaltSize || nonce.Length != NonceSize || tag.Length != TagSize)
            throw Damaged();

        var plain = new byte[cipher.Length];
        var key = DeriveKey(passphrase, salt, envelope.Iterations);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, cipher, tag, plain, Header(envelope.Version, envelope.Kdf!, envelope.Iterations, salt));
        }
        catch (AuthenticationTagMismatchException)
        {
            throw new ExportFileException(ExportProblem.WrongPassphrase,
                "The passphrase doesn't open this file. Check it with the sender; if it is right, the file was changed after export.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }

        try
        {
            var content = JsonSerializer.Deserialize<ExportContent>(plain, Json);
            if (content?.Variables is not { Count: > 0 } variables
                || variables.Any(v => v is null || VariableName.Problem(v.Name) is not null || VariableValue.Problem(v.Value) is not null))
            {
                throw Damaged();
            }

            return content with
            {
                From = content.From ?? "",
                Variables = variables.Select(v => v with { UsedIn = v.UsedIn ?? "", Notes = v.Notes ?? "" }).ToList(),
            };
        }
        catch (JsonException)
        {
            throw Damaged();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <summary>Returns why <paramref name="passphrase"/> is too weak for an export, or null when it will do.</summary>
    public static string? PassphraseProblem(string? passphrase)
        => NormalizePassphrase(passphrase ?? "").Length < MinimumPassphraseLength
            ? $"Use a passphrase of at least {MinimumPassphraseLength} letters or digits."
            : null;

    /// <summary>
    /// Case, spaces and dashes don't count, so <c>K7MQ 9XTR 4PBZ W2ND</c> opens a file made with
    /// <c>k7mq-9xtr-4pbz-w2nd</c>: what was read out on the phone works however it was typed.
    /// </summary>
    internal static string NormalizePassphrase(string passphrase)
    {
        var text = new StringBuilder(passphrase.Length);
        foreach (var c in passphrase.Normalize(NormalizationForm.FormC))
        {
            if (!char.IsWhiteSpace(c) && c != '-')
                text.Append(char.ToLowerInvariant(c));
        }

        return text.ToString();
    }

    private static Envelope ReadEnvelope(byte[] file)
    {
        if (file.Length > MaxFileSize)
            throw NotAnExport();

        Envelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<Envelope>(file, Json);
        }
        catch (JsonException)
        {
            throw NotAnExport();
        }

        if (envelope?.Format != FormatName)
            throw NotAnExport();
        if (envelope.Version > Version)
        {
            throw new ExportFileException(ExportProblem.NewerVersion,
                "A newer EnvKeeper made this file. Update EnvKeeper, then import it again.");
        }

        if (envelope.Version != Version || envelope.Kdf != Kdf
            || envelope.Iterations is < MinimumIterations or > MaximumIterations
            || envelope.Salt is null || envelope.Nonce is null || envelope.Tag is null || envelope.Data is null)
        {
            throw Damaged();
        }

        return envelope;
    }

    private static byte[] DeriveKey(string passphrase, byte[] salt, int iterations)
        => Rfc2898DeriveBytes.Pbkdf2(NormalizePassphrase(passphrase), salt, iterations, HashAlgorithmName.SHA256, KeySize);

    private static byte[] Header(int version, string kdf, int iterations, byte[] salt)
        => Encoding.UTF8.GetBytes(string.Join('|',
            FormatName, version.ToString(CultureInfo.InvariantCulture), kdf,
            iterations.ToString(CultureInfo.InvariantCulture), Convert.ToBase64String(salt)));

    private static ExportFileException NotAnExport()
        => new(ExportProblem.NotAnExport, "This isn't an EnvKeeper export file.");

    private static ExportFileException Damaged()
        => new(ExportProblem.Damaged, "This export file is damaged. Ask the sender to export it again.");

    private sealed class Envelope
    {
        public string? Format { get; set; }

        public int Version { get; set; }

        public string? Kdf { get; set; }

        public int Iterations { get; set; }

        public string? Salt { get; set; }

        public string? Nonce { get; set; }

        public string? Tag { get; set; }

        public string? Data { get; set; }
    }
}
