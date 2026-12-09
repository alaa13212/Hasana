using System.Security.Cryptography;
using System.Text;

namespace Hasana.Domain.Extensions;

/// <summary>SHA-256 hashes of tokens.</summary>
public static class TokenHashes
{
    /// <summary>The length of a hash <see cref="Of" /> returns.</summary>
    public const int LENGTH = 64;

    /// <summary>The SHA-256 hash of <paramref name="token" />'s UTF-8 bytes, in lower-case hexadecimal.</summary>
    public static string Of(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
