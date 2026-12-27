using System.Buffers.Text;
using System.Security.Cryptography;
using Hasana.Application.Refusals;
using Hasana.Domain.Push;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Push;

internal sealed class PushKeys(HasanaDbContext db, IOrganisationSecrets secrets, ILogger<PushKeys> logger) : IPushKeys
{
    public async Task<string?> ReadPublicKeyAsync(CancellationToken cancellationToken)
    {
        string? publicKey = null;
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            PushKeyPair? pair = await db.PushKeyPairs.SingleOrDefaultAsync(cancellationToken);
            if (pair is null || TryDecrypt(pair) is null)
                pair = await MakeAsync(pair, cancellationToken);

            publicKey = pair?.PublicKey;
        });
        return publicKey;
    }

    public async Task<PushSigningKeys?> FindSigningKeysAsync(CancellationToken cancellationToken)
    {
        PushKeyPair? pair = await db.PushKeyPairs.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return pair is not null && TryDecrypt(pair) is { } privateKey ? new PushSigningKeys(pair.PublicKey, privateKey) : null;
    }

    /// <summary>Saves a new pair in place of <paramref name="replaced" />, if any; null when the install has no secret key.</summary>
    private async Task<PushKeyPair?> MakeAsync(PushKeyPair? replaced, CancellationToken cancellationToken)
    {
        using ECDiffieHellman key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        ECParameters parameters = key.ExportParameters(includePrivateParameters: true);
        string encrypted;
        try
        {
            encrypted = secrets.Encrypt(Base64Url.EncodeToString(parameters.D), SecretPlace.PUSH_PRIVATE_KEY);
        }
        catch (RefusedException)
        {
            return null;
        }

        PushKeyPair pair = replaced ?? db.PushKeyPairs.Add(new PushKeyPair()).Entity;
        pair.PublicKey = Base64Url.EncodeToString(PushPoint.Encode(parameters.Q));
        pair.EncryptedPrivateKey = encrypted;
        await db.SaveChangesAsync(cancellationToken);
        return pair;
    }

    /// <summary>The private key of <paramref name="pair" />; null when it cannot be read, as after the secret key changed.</summary>
    private string? TryDecrypt(PushKeyPair pair)
    {
        try
        {
            return secrets.Decrypt(pair.EncryptedPrivateKey, SecretPlace.PUSH_PRIVATE_KEY);
        }
        catch (Exception exception) when (UnreadableSecrets.Match(exception))
        {
            logger.LogWarning("The push key pair cannot be read with the install's secret key. Reason={Reason}", exception.Message);
            return null;
        }
    }
}
