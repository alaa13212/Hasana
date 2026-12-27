using System.Security.Cryptography;
using System.Text;
using Hasana.Application.Refusals;
using Microsoft.Extensions.Configuration;

namespace Hasana.Infrastructure.Secrets;

/// <summary>Encrypts and decrypts organisation secrets kept at rest, such as a sign-in provider's client secret.</summary>
internal sealed class OrganisationSecrets : IOrganisationSecrets
{
    /// <summary>The install configuration key that holds the secret key.</summary>
    public const string KEY_SETTING = "Hasana:SecretKey";

    /// <summary>The fewest characters the secret key has.</summary>
    private const int MIN_KEY_LENGTH = 32;

    private const string FORMAT_PREFIX = "v2:";
    private const int KEY_BYTES = 32;
    private const string KEY_PURPOSE = "Hasana organisation secrets";

    private readonly byte[]? _key;

    public OrganisationSecrets(IConfiguration configuration)
    {
        string? setting = configuration[KEY_SETTING];
        if (string.IsNullOrEmpty(setting))
            return;
        if (setting.Length < MIN_KEY_LENGTH)
            throw new InvalidOperationException($"Set Hasana__SecretKey to at least {MIN_KEY_LENGTH} random characters, not {setting.Length}.");

        _key = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(setting), KEY_BYTES, info: Encoding.UTF8.GetBytes(KEY_PURPOSE));
    }

    /// <summary>Encrypts <paramref name="secret" /> to be kept in <paramref name="place" />; refuses with <see cref="Refusal.SecretKeyNotSet" /> when the install has no secret key.</summary>
    public string Encrypt(string secret, SecretPlace place)
    {
        byte[] key = _key ?? throw new RefusedException(Refusal.SecretKeyNotSet);
        byte[] plain = Encoding.UTF8.GetBytes(secret);
        byte[] sealedBytes = new byte[AesGcm.NonceByteSizes.MaxSize + AesGcm.TagByteSizes.MaxSize + plain.Length];
        Span<byte> nonce = sealedBytes.AsSpan(0, AesGcm.NonceByteSizes.MaxSize);
        Span<byte> tag = sealedBytes.AsSpan(nonce.Length, AesGcm.TagByteSizes.MaxSize);
        RandomNumberGenerator.Fill(nonce);
        using AesGcm aes = new(key, tag.Length);
        aes.Encrypt(nonce, plain, sealedBytes.AsSpan(nonce.Length + tag.Length), tag, BindingTo(place));
        return FORMAT_PREFIX + Convert.ToBase64String(sealedBytes);
    }

    /// <summary>The secret <see cref="Encrypt" /> sealed into <paramref name="encrypted" /> for <paramref name="place" />; fails when it was sealed for another place.</summary>
    public string Decrypt(string encrypted, SecretPlace place)
    {
        byte[] key = _key ?? throw new InvalidOperationException("Set Hasana__SecretKey to the key the organisation's secrets were encrypted with.");
        if (!encrypted.StartsWith(FORMAT_PREFIX, StringComparison.Ordinal))
            throw new InvalidOperationException("An organisation secret is not in a format this Hasana release reads.");

        byte[] sealedBytes = Convert.FromBase64String(encrypted[FORMAT_PREFIX.Length..]);
        ReadOnlySpan<byte> nonce = sealedBytes.AsSpan(0, AesGcm.NonceByteSizes.MaxSize);
        ReadOnlySpan<byte> tag = sealedBytes.AsSpan(nonce.Length, AesGcm.TagByteSizes.MaxSize);
        ReadOnlySpan<byte> cipher = sealedBytes.AsSpan(nonce.Length + tag.Length);
        byte[] plain = new byte[cipher.Length];
        using AesGcm aes = new(key, tag.Length);
        aes.Decrypt(nonce, cipher, tag, plain, BindingTo(place));
        return Encoding.UTF8.GetString(plain);
    }

    private static byte[] BindingTo(SecretPlace place) => Encoding.UTF8.GetBytes(place.ToString());
}
