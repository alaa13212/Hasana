using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hasana.Domain.Push;

/// <summary>The key pair Hasana names itself to push services with; one row at most.</summary>
public sealed class PushKeyPair
{
    /// <summary>The id of the one row.</summary>
    public const int ID = 1;

    /// <summary>The longest address of Hasana kept.</summary>
    public const int MAX_CONTACT_LENGTH = 500;

    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; set; } = ID;

    /// <summary>The public key browsers are given, as Base64URL text.</summary>
    [StringLength(PushDevice.MAX_KEY_LENGTH)] public string PublicKey { get; set; } = string.Empty;

    /// <summary>The private key as Base64URL text, encrypted at rest.</summary>
    [ConcurrencyCheck]
    public string EncryptedPrivateKey { get; set; } = string.Empty;

    /// <summary>The https address of Hasana that push services are told; null while Hasana was only opened over plain HTTP.</summary>
    [StringLength(MAX_CONTACT_LENGTH)] public string? Contact { get; set; }
}
