using Hasana.Application.Refusals;
using Hasana.Application.Turnstile;
using Hasana.Application.Validation;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.Turnstile;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Turnstile;

internal sealed class TurnstileService(HasanaDbContext db, ITurnstileClient client, IOrganisationSecrets secrets, ICurrentPerson currentPerson, TimeProvider clock) : ITurnstileService
{
    /// <summary>What Cloudflare is asked about to learn whether it knows a secret; it gives no visitor this token.</summary>
    private const string NO_TOKEN = "hasana-checks-the-secret";

    public async Task<TurnstileSettings> GetSettingsAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        TurnstileKeys? keys = await db.TurnstileKeys.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return TurnstileSettings.From(keys, keys is null || CanRead(keys));
    }

    public async Task<TurnstileSettings> SaveKeysAsync(TurnstileKeysForm form, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        string secret = form.Secret.Trim();
        string encrypted = secrets.Encrypt(secret, SecretPlace.TURNSTILE_SECRET);
        TurnstileAnswer answer = await client.AskAsync(secret, NO_TOKEN, cancellationToken);
        if (answer == TurnstileAnswer.KeysRefused)
            throw new RefusedException(Refusal.TurnstileKeysRefused);

        return await ChangeAsync(before =>
        {
            TurnstileKeys keys = before ?? db.TurnstileKeys.Add(new TurnstileKeys()).Entity;
            keys.SiteKey = form.SiteKey.Trim();
            keys.EncryptedSecret = encrypted;
            keys.State = answer == TurnstileAnswer.Unreachable || !form.IsSiteKeyChecked ? TurnstileKeyState.Unchecked : TurnstileKeyState.Accepted;
            return keys;
        }, cancellationToken);
    }

    public Task<TurnstileSettings> RemoveKeysAsync(CancellationToken cancellationToken) => ChangeAsync(before =>
    {
        if (before is not null)
            db.TurnstileKeys.Remove(before);

        return null;
    }, cancellationToken);

    /// <summary>Has <paramref name="change" /> put other keys, null for none, in place of those before, and records in the change list that they changed.</summary>
    private async Task<TurnstileSettings> ChangeAsync(Func<TurnstileKeys?, TurnstileKeys?> change, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        TurnstileKeys? after = null;
        await db.ChangeHoldingTurnstileAsync(async () =>
        {
            TurnstileKeys? before = await db.TurnstileKeys.SingleOrDefaultAsync(cancellationToken);
            after = change(before);
            if (OrganisationSettingChange.OfKeys(OrganisationSetting.TurnstileKeys, new RecordedKeysChange(before is not null, after is not null)) is { } entry)
            {
                entry.RecordAuthor(admin, clock.GetUtcNow());
                db.OrganisationSettingChanges.Add(entry);
            }

            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
        return TurnstileSettings.From(after, isSecretReadable: true);
    }

    /// <summary>Whether the secret of <paramref name="keys" /> can be read, which it cannot after the secret key changed.</summary>
    private bool CanRead(TurnstileKeys keys)
    {
        try
        {
            secrets.Decrypt(keys.EncryptedSecret, SecretPlace.TURNSTILE_SECRET);
            return true;
        }
        catch (Exception exception) when (UnreadableSecrets.Match(exception))
        {
            return false;
        }
    }
}
