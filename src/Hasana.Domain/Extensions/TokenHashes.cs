using System.Security.Cryptography;
using System.Text;

namespace Hasana.Domain.Extensions;

/// <summary>SHA-256 hashes, such as of tokens and of the content of files.</summary>
public static class TokenHashes
{
    /// <summary>The length of a hash.</summary>
    public const int LENGTH = 64;

    /// <summary>The SHA-256 hash of <paramref name="token" />'s UTF-8 bytes, in lower-case hexadecimal.</summary>
    public static string Of(string token) => OfContent(Encoding.UTF8.GetBytes(token));

    /// <summary>The SHA-256 hash of <paramref name="content" />, in lower-case hexadecimal.</summary>
    public static string OfContent(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));
}
