using System.Buffers.Text;
using System.Security.Cryptography;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Unguessable tokens for links, states and nonces.</summary>
internal static class RandomTokens
{
    private const int TOKEN_BYTES = 32;

    /// <summary>A new token of 256 random bits, URL-safe base64 without padding.</summary>
    public static string Create() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TOKEN_BYTES));
}
