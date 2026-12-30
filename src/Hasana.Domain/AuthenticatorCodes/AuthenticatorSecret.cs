using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.AuthenticatorCodes;

/// <summary>
///     The secret an authenticator app and Hasana share, as Base32 text, and the six-digit codes it shows (RFC 6238,
///     SHA-1, 30-second steps).
/// </summary>
public readonly record struct AuthenticatorSecret(string Text)
{
    /// <summary>The digits in a code.</summary>
    public const int DIGITS = 6;

    /// <summary>The bytes in a secret.</summary>
    public const int SECRET_BYTES = 20;

    /// <summary>The characters of an issuer that its address holds, so that its QR code stays easy to scan.</summary>
    private const int ISSUER_LENGTH = 30;

    /// <summary>The characters of an account that its address holds.</summary>
    private const int ACCOUNT_LENGTH = 64;

    private const string OTPAUTH_PREFIX = "otpauth://totp/";

    private const int STEP_SECONDS = 30;

    /// <summary>How many steps before and after the current one still match, to forgive clocks that drift.</summary>
    private const int DRIFT_STEPS = 1;

    private const int OFFSET_MASK = 0x0F;

    private const int SIGN_MASK = 0x7FFFFFFF;

    private const int TRUNCATED_BYTES = 4;

    private const int CODE_MODULUS = 1_000_000;

    /// <summary>A new random secret.</summary>
    public static AuthenticatorSecret Create() => new(Base32.Encode(RandomNumberGenerator.GetBytes(SECRET_BYTES)));

    /// <summary>Whether <paramref name="text" /> is Base32 text for exactly <see cref="SECRET_BYTES" /> bytes.</summary>
    public static bool IsValid(string text) => Base32.TryDecode(text)?.Length == SECRET_BYTES;

    /// <summary>The number of the 30-second step that holds <paramref name="time" />.</summary>
    public static long StepAt(DateTimeOffset time) => time.ToUnixTimeSeconds() / STEP_SECONDS;

    /// <summary>The code this secret shows during <paramref name="step" />.</summary>
    public string CodeAt(long step)
    {
        byte[] key = Base32.TryDecode(Text) ?? throw new InvalidOperationException("The secret is not Base32 text.");
        Span<byte> counter = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        byte[] hash = HMACSHA1.HashData(key, counter);
        int offset = hash[^1] & OFFSET_MASK;
        int truncated = BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(offset, TRUNCATED_BYTES)) & SIGN_MASK;
        return (truncated % CODE_MODULUS).ToString($"D{DIGITS}", CultureInfo.InvariantCulture);
    }

    /// <summary>The otpauth address that holds this secret for <paramref name="account" /> at <paramref name="issuer" />, which an authenticator app opens; it holds only the start of a long name.</summary>
    public string AddressFor(string issuer, string account)
    {
        string name = Uri.EscapeDataString(StartOf(issuer, ISSUER_LENGTH));
        return $"{OTPAUTH_PREFIX}{name}:{Uri.EscapeDataString(StartOf(account, ACCOUNT_LENGTH))}?secret={Text}&issuer={name}";
    }

    /// <summary>The step whose code is <paramref name="typed" />, white space aside, within the drift of <paramref name="now" />; null when none matches.</summary>
    public long? MatchingStep(string typed, DateTimeOffset now)
    {
        string code = string.Concat(typed.Where(character => !char.IsWhiteSpace(character)));
        long current = StepAt(now);
        for (long step = current - DRIFT_STEPS; step <= current + DRIFT_STEPS; step++)
        {
            if (IsSameCode(CodeAt(step), code))
                return step;
        }

        return null;
    }

    /// <summary><paramref name="name" />, or its first <paramref name="length" /> characters and an ellipsis when it is longer.</summary>
    private static string StartOf(string name, int length) =>
        name.EnumerateRunes().Count() <= length ? name : string.Concat(name.EnumerateRunes().Take(length)).TrimEnd() + "…";

    private static bool IsSameCode(string expected, string given) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(given));
}
