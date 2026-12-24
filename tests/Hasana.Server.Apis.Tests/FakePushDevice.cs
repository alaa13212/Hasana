using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Hasana.Application.Push;

namespace Hasana.Server.Apis.Tests;

/// <summary>A browser's side of push: its address at a push service, and the keys only it reads messages with.</summary>
internal sealed class FakePushDevice : IDisposable
{
    private const int SALT_BYTES = 16;
    private const int KEY_LENGTH_AT = 20;
    private const int KEY_AT = 21;
    private const int TAG_BYTES = 16;
    private const byte LAST_RECORD = 0x02;

    private readonly ECDiffieHellman _key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
    private readonly byte[] _secret = RandomNumberGenerator.GetBytes(16);

    /// <summary>The address the device is reached at.</summary>
    public string Address { get; set; } = $"https://fcm.googleapis.com/fcm/send/{Guid.NewGuid()}";

    /// <summary>What the browser hands Hasana when push is turned on there.</summary>
    public PushDeviceForm Form => new() { Address = Address, PublicKey = Base64Url.EncodeToString(PublicKey), Secret = Base64Url.EncodeToString(_secret) };

    private byte[] PublicKey => Uncompressed(_key.ExportParameters(false).Q);

    /// <summary>The text of a message encrypted for the device as RFC 8291 says, in one record.</summary>
    public string Decrypt(byte[] body)
    {
        byte[] salt = body[..SALT_BYTES];
        byte[] senderKey = body[KEY_AT..(KEY_AT + body[KEY_LENGTH_AT])];
        byte[] cipher = body[(KEY_AT + senderKey.Length)..^TAG_BYTES];
        Assert.True(BinaryPrimitives.ReadUInt32BigEndian(body.AsSpan(SALT_BYTES)) >= cipher.Length + TAG_BYTES);
        using ECDiffieHellman sender = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = senderKey[1..33], Y = senderKey[33..] } });
        byte[] shared = HKDF.DeriveKey(HashAlgorithmName.SHA256, _key.DeriveRawSecretAgreement(sender.PublicKey), 32, _secret, [.. "WebPush: info\0"u8, .. PublicKey, .. senderKey]);
        byte[] contentKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 16, salt, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
        byte[] nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 12, salt, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));
        byte[] plain = new byte[cipher.Length];
        using AesGcm aes = new(contentKey, TAG_BYTES);
        aes.Decrypt(nonce, cipher, body[^TAG_BYTES..], plain);
        int end = Array.LastIndexOf(plain, LAST_RECORD);
        return Encoding.UTF8.GetString(plain, 0, end);
    }

    public void Dispose() => _key.Dispose();

    private static byte[] Uncompressed(ECPoint point) => [0x04, .. point.X!, .. point.Y!];
}
