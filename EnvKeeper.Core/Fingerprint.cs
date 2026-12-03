using System.Security.Cryptography;
using System.Text;

namespace EnvKeeper.Core;

/// <summary>
/// A short check number for a value, so two people can tell whether they hold the same value without
/// showing it: the first 4 bytes of the SHA-256 of the trimmed value (UTF-8), as 8 hex digits.
/// Too short to guess the value from; long enough that two different values practically never share one.
/// </summary>
public static class Fingerprint
{
    public static string Of(string value)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(value.Trim()), hash);
        return Convert.ToHexString(hash[..4]);
    }
}
