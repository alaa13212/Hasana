using Hasana.Application.Refusals;
using Hasana.Domain.Turnstile;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Turnstile;

internal sealed class RobotChecks(HasanaDbContext db, ITurnstileClient client, IOrganisationSecrets secrets, INoticeProducer notices, ILogger<RobotChecks> logger) : IRobotChecks
{
    /// <summary>The longest token Cloudflare gives.</summary>
    private const int MAX_TOKEN_LENGTH = 2048;

    public Task<string?> FindSiteKeyAsync(CancellationToken cancellationToken) =>
        db.TurnstileKeys.Select(keys => keys.SiteKey).SingleOrDefaultAsync(cancellationToken);

    public async Task RequirePassedAsync(string? token, CancellationToken cancellationToken)
    {
        if (await db.TurnstileKeys.AsNoTracking().SingleOrDefaultAsync(cancellationToken) is not { } keys)
            return;

        if (string.IsNullOrWhiteSpace(token) || token.Length > MAX_TOKEN_LENGTH)
            throw new RefusedException(Refusal.RobotCheckNotPassed);

        TurnstileAnswer answer = await client.AskAsync(Decrypt(keys), token, cancellationToken);
        if (answer is TurnstileAnswer.Passed or TurnstileAnswer.KeysRefused)
            await RecordAsync(keys, answer == TurnstileAnswer.Passed ? TurnstileKeyState.Accepted : TurnstileKeyState.Refused, cancellationToken);

        if (answer == TurnstileAnswer.NotPassed)
            throw new RefusedException(Refusal.RobotCheckNotPassed);

        if (answer != TurnstileAnswer.Passed)
            throw new RefusedException(Refusal.RobotCheckUnreachable);
    }

    /// <summary>The secret of <paramref name="keys" />; refuses with <see cref="Refusal.RobotCheckUnreachable" /> one that cannot be read, as after the secret key changed.</summary>
    private string Decrypt(TurnstileKeys keys)
    {
        try
        {
            return secrets.Decrypt(keys.EncryptedSecret, SecretPlace.TURNSTILE_SECRET);
        }
        catch (Exception exception) when (UnreadableSecrets.Match(exception))
        {
            logger.LogError("Turnstile: the secret key cannot be read with the install's Hasana__SecretKey, so nobody without an account can send a form. Enter the keys again. Reason={Reason}", exception.Message);
            throw new RefusedException(Refusal.RobotCheckUnreachable);
        }
    }

    /// <summary>Records what Cloudflare came to say of the keys it was <paramref name="asked" /> with, unless others replaced them, and tells the workspace admins when it refuses them.</summary>
    private async Task RecordAsync(TurnstileKeys asked, TurnstileKeyState state, CancellationToken cancellationToken)
    {
        if (asked.State == state)
            return;

        await db.ChangeHoldingTurnstileAsync(async () =>
        {
            TurnstileKeys? keys = await db.TurnstileKeys.SingleOrDefaultAsync(cancellationToken);
            if (keys is null || keys.EncryptedSecret != asked.EncryptedSecret || keys.State == state)
                return;

            keys.State = state;
            if (state == TurnstileKeyState.Refused)
                await notices.ProduceTurnstileRefusedAsync(cancellationToken);

            await db.SaveChangesAsync(cancellationToken);
        });
    }
}
