using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace EnvKeeper.Core;

public enum SecretFormat
{
    /// <summary>44 characters for 32 bytes; may contain '+', '/' and ends with '='.</summary>
    Base64,

    /// <summary>43 characters for 32 bytes; only letters, digits, '-' and '_', so a double-click selects all of it.</summary>
    Base64Url,

    /// <summary>64 characters for 32 bytes; 0-9 and a-f.</summary>
    Hex,
}

/// <summary>New random secrets, from the operating system's cryptographic random number generator.</summary>
public static class SecretGenerator
{
    /// <summary>32 bytes = 256 bits, the size of the existing deploy tokens.</summary>
    public const int DefaultByteCount = 32;

    public static string Generate(SecretFormat format, int byteCount = DefaultByteCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(byteCount, 16);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(byteCount, 1024);

        var bytes = RandomNumberGenerator.GetBytes(byteCount);
        try
        {
            return format switch
            {
                SecretFormat.Base64 => Convert.ToBase64String(bytes),
                SecretFormat.Base64Url => Base64Url.EncodeToString(bytes),
                SecretFormat.Hex => Convert.ToHexStringLower(bytes),
                _ => throw new ArgumentOutOfRangeException(nameof(format)),
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>How many characters <see cref="Generate"/> returns.</summary>
    public static int LengthOf(SecretFormat format, int byteCount = DefaultByteCount) => format switch
    {
        SecretFormat.Base64 => (byteCount + 2) / 3 * 4,
        SecretFormat.Base64Url => (byteCount * 4 + 2) / 3,
        SecretFormat.Hex => byteCount * 2,
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };
}

/// <summary>Passphrases for export files, made to be read out over the phone.</summary>
public static class PassphraseGenerator
{
    /// <summary>No i, l, o, 0 or 1: nothing that looks or sounds alike.</summary>
    internal const string Alphabet = "abcdefghjkmnpqrstuvwxyz23456789";

    /// <summary>Four groups of four characters, e.g. <c>k7mq-9xtr-4pbz-w2nd</c>: about 79 bits.</summary>
    public static string Generate()
    {
        var text = new StringBuilder(19);
        for (var group = 0; group < 4; group++)
        {
            if (group > 0)
                text.Append('-');
            for (var i = 0; i < 4; i++)
                text.Append(Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)]);
        }

        return text.ToString();
    }
}
