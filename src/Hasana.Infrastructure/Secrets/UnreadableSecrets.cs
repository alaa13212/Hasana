using System.Security.Cryptography;

namespace Hasana.Infrastructure.Secrets;

/// <summary>Tells the failures of reading a sealed secret, such as after the secret key changed, from other faults.</summary>
internal static class UnreadableSecrets
{
    public static bool Match(Exception exception) => exception is InvalidOperationException or CryptographicException or FormatException or ArgumentException;
}
