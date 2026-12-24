using System.Buffers.Text;
using System.Security.Cryptography;

namespace Hasana.Infrastructure.Push;

/// <summary>Public keys as Web Push writes them: a point of the P-256 curve in uncompressed form.</summary>
internal static class PushPoint
{
    private const byte UNCOMPRESSED = 0x04;
    private const int COORDINATE_BYTES = 32;

    public static byte[] Encode(ECPoint point) => [UNCOMPRESSED, .. point.X!, .. point.Y!];

    /// <summary>Whether <paramref name="text" /> is a public key on the curve as Base64URL text.</summary>
    public static bool IsValid(string text)
    {
        if (!Base64Url.IsValid(text) || Base64Url.DecodeFromChars(text) is not [UNCOMPRESSED, .. { Length: 2 * COORDINATE_BYTES } coordinates])
            return false;

        try
        {
            ECPoint point = new() { X = coordinates[..COORDINATE_BYTES], Y = coordinates[COORDINATE_BYTES..] };
            using ECDiffieHellman key = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = point });
            return true;
        }
        catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
        {
            return false;
        }
    }
}
