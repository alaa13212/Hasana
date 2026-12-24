using System.Buffers.Text;
using System.Security.Cryptography;
using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Domain.Push;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Push;

internal sealed class PushKeys(HasanaDbContext db, IOrganisationSecrets secrets, IHasanaAddress address, ILogger<PushKeys> logger) : IPushKeys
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

    public async Task KeepContactAsync(CancellationToken cancellationToken)
    {
        string root = address.Root;
        if (root.Length <= PushKeyPair.MAX_CONTACT_LENGTH && root.StartsWith($"{Uri.UriSchemeHttps}://", StringComparison.OrdinalIgnoreCase))
            await db.PushKeyPairs.Where(pair => pair.Contact != root).ExecuteUpdateAsync(set => set.SetProperty(pair => pair.Contact, root), cancellationToken);
    }

    public async Task<PushSigningKeys?> FindSigningKeysAsync(CancellationToken cancellationToken)
    {
        PushKeyPair? pair = await db.PushKeyPairs.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return pair is not null && TryDecrypt(pair) is { } privateKey ? new PushSigningKeys(pair.PublicKey, privateKey, pair.Contact) : null;
    }

    /// <summary>Saves a new pair in place of <paramref name="replaced" />, if any; null when the install has no secret key.</summary>
    private async Task<PushKeyPair?> MakeAsync(PushKeyPair? replaced, CancellationToken cancellationToken)
    {
        using ECDiffieHellman key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        ECParameters parameters = key.ExportParameters(includePrivateParameters: true);
        string encrypted;
        try
        {
            encrypted = secrets.Encrypt(Base64Url.EncodeToString(parameters.D));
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
            return secrets.Decrypt(pair.EncryptedPrivateKey);
        }
        catch (Exception exception) when (UnreadableSecrets.Match(exception))
        {
            logger.LogWarning("The push key pair cannot be read with the install's secret key. Reason={Reason}", exception.Message);
            return null;
        }
    }
}
