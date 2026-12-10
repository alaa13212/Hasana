using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Hasana.Domain.People;

/// <summary>The secret in an emailed or copied link, and the hash Hasana keeps instead of it.</summary>
public readonly record struct SecretToken(string Value, string Hash)
{
    /// <summary>The length of <see cref="Hash" />: a SHA-256 hash in hexadecimal.</summary>
    public const int HASH_LENGTH = 64;

    private const int SECRET_BYTES = 32;

    public static SecretToken Create()
    {
        string value = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(SECRET_BYTES));
        return new SecretToken(value, HashOf(value));
    }

    /// <summary>The hash a link's secret is looked up by.</summary>
    public static string HashOf(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
