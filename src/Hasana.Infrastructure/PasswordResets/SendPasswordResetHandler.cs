using Hasana.Application.Email;
using Hasana.Application.Jobs;
using Hasana.Application.PasswordResets;
using Hasana.Domain.PasswordResets;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Email;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.PasswordResets;

/// <summary>Emails a new password reset link, unless password sign-in is off, nobody has a password account with the email, their email is outdated or another link is on its way or was emailed to them just before.</summary>
internal sealed class SendPasswordResetHandler(
    HasanaDbContext db,
    IEmailSender sender,
    IEmailWriter writer,
    IEmailBranding branding,
    TimeProvider clock,
    ILogger<SendPasswordResetHandler> logger) : IJobHandler<SendPasswordReset>
{
    /// <summary>How long sending a reset email may take.</summary>
    internal static readonly TimeSpan SEND_LIMIT = TimeSpan.FromSeconds(30);

    public async Task HandleAsync(SendPasswordReset job, CancellationToken cancellationToken)
    {
        if (await db.IsPasswordSignInOffAsync(cancellationToken))
            return;

        SecretToken token = SecretToken.Create();
        Person? person = null;
        await db.ChangeTogetherAsync(async () => person = await KeepAsync(token, job.Email, cancellationToken));
        if (person is null)
            return;

        IQueryable<PasswordReset> kept = db.PasswordResets.Where(reset => reset.TokenHash == token.Hash);
        try
        {
            await SendAsync(person, token, cancellationToken);
        }
        catch (Exception exception)
        {
            await kept.ExecuteDeleteAsync(CancellationToken.None);
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogError(exception, "Password reset email to PersonId={PersonId} failed", person.Id);
            return;
        }

        DateTimeOffset now = clock.GetUtcNow();
        await kept.ExecuteUpdateAsync(update => update.SetProperty(reset => reset.EmailedAt, now), CancellationToken.None);
    }

    /// <summary>Emails the link with <paramref name="token" />; throws once <see cref="SEND_LIMIT" /> has passed.</summary>
    private async Task SendAsync(Person person, SecretToken token, CancellationToken cancellationToken)
    {
        using CancellationTokenSource limit = new(SEND_LIMIT, clock);
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        EmailBrand brand = await branding.ReadAsync(stop.Token);
        await sender.SendAsync(writer.PasswordReset(new PasswordResetEmail(person, token.Value, brand)), stop.Token).WaitAsync(stop.Token);
    }

    /// <summary>Saves <paramref name="token" /> as the password reset of the person with <paramref name="email" /> and a password account; that person, or null with nothing saved when none is to be emailed.</summary>
    private async Task<Person?> KeepAsync(SecretToken token, string email, CancellationToken cancellationToken)
    {
        await db.HoldEmailAsync(email, cancellationToken);
        Person? person = await db.People.SingleOrDefaultAsync(candidate => candidate.Email == email && candidate.PasswordHash != null, cancellationToken);
        if (person is null)
            return null;

        if (await db.People.Where(Person.HAS_OUTDATED_EMAIL).AnyAsync(candidate => candidate.Id == person.Id, cancellationToken))
        {
            logger.LogWarning("Password reset email to PersonId={PersonId} not sent, the sign-in provider last gave another email for them", person.Id);
            return null;
        }

        DateTimeOffset now = clock.GetUtcNow();
        PasswordReset? reset = await db.PasswordResets.SingleOrDefaultAsync(candidate => candidate.PersonId == person.Id, cancellationToken);
        if (reset is not null && now < NextSendAt(reset))
            return null;

        reset ??= db.PasswordResets.Add(new PasswordReset { Person = person }).Entity;
        reset.TokenHash = token.Hash;
        reset.EmailedAt = null;
        reset.ExpiresAt = now + PasswordResetLink.LIFETIME;
        await db.SaveChangesAsync(cancellationToken);
        return person;
    }

    /// <summary>When a new link may replace <paramref name="reset" />: <see cref="PasswordResetLink.RESEND_WAIT" /> after it was emailed, or, while it is not, once sending it has run out of time.</summary>
    private static DateTimeOffset NextSendAt(PasswordReset reset) =>
        reset.EmailedAt is { } emailedAt
            ? emailedAt + PasswordResetLink.RESEND_WAIT
            : reset.ExpiresAt - PasswordResetLink.LIFETIME + SEND_LIMIT;
}
