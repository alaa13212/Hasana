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

/// <summary>
///     Emails a new password reset link, unless password sign-in is off, the request is older than a link lasts, nobody has a password account with the email, their email is outdated or another link
///     was emailed to them just before. A request from before that link, whose worker may have stopped while sending it, waits until a new one may be sent.
/// </summary>
internal sealed class SendPasswordResetHandler(
    HasanaDbContext db,
    IPasswordResetQueue requests,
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
        if (clock.GetUtcNow() > job.AskedAt + PasswordResetLink.LIFETIME || await db.IsPasswordSignInOffAsync(cancellationToken))
            return;

        SecretToken token = SecretToken.Create();
        Person? person = null;
        await db.ChangeTogetherAsync(async () => person = await KeepAsync(token, job, cancellationToken));
        if (person is null)
            return;

        try
        {
            await SendAsync(person, token, cancellationToken);
        }
        catch (Exception exception)
        {
            if (!cancellationToken.IsCancellationRequested)
                logger.LogError(exception, "Password reset email to PersonId={PersonId} failed", person.Id);

            await db.PasswordResets.Where(reset => reset.TokenHash == token.Hash)
                .ExecuteUpdateAsync(update => update.SetProperty(reset => reset.EmailedAt, (DateTimeOffset?)null), CancellationToken.None);
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Emails the link with <paramref name="token" />; throws once <see cref="SEND_LIMIT" /> has passed.</summary>
    private async Task SendAsync(Person person, SecretToken token, CancellationToken cancellationToken)
    {
        using CancellationTokenSource limit = new(SEND_LIMIT, clock);
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        EmailBrand brand = await branding.ReadAsync(stop.Token);
        await sender.SendAsync(writer.PasswordReset(new PasswordResetEmail(person, token.Value, brand)), stop.Token).WaitAsync(stop.Token);
    }

    /// <summary>Saves <paramref name="token" /> as the password reset of the person with a password account whom <paramref name="job" /> is for; that person, or null with no token saved when none is to be emailed now.</summary>
    private async Task<Person?> KeepAsync(SecretToken token, SendPasswordReset job, CancellationToken cancellationToken)
    {
        await db.HoldEmailAsync(job.Email, cancellationToken);
        Person? person = await db.People.SingleOrDefaultAsync(candidate => candidate.Email == job.Email && candidate.PasswordHash != null, cancellationToken);
        if (person is null)
            return null;

        if (await db.People.Where(Person.HAS_OUTDATED_EMAIL).AnyAsync(candidate => candidate.Id == person.Id, cancellationToken))
        {
            logger.LogWarning("Password reset email to PersonId={PersonId} not sent, the sign-in provider last gave another email for them", person.Id);
            return null;
        }

        DateTimeOffset now = clock.GetUtcNow();
        PasswordReset reset = await db.PasswordResets.SingleOrDefaultAsync(candidate => candidate.PersonId == person.Id, cancellationToken)
                              ?? db.PasswordResets.Add(new PasswordReset { Person = person }).Entity;
        if (reset.EmailedAt is { } emailedAt && now < emailedAt + PasswordResetLink.RESEND_WAIT)
        {
            if (job.AskedAt < emailedAt)
                await requests.EnqueueAsync(job, emailedAt + PasswordResetLink.RESEND_WAIT, cancellationToken);

            return null;
        }

        reset.TokenHash = token.Hash;
        reset.EmailedAt = now;
        reset.ExpiresAt = now + PasswordResetLink.LIFETIME;
        await db.SaveChangesAsync(cancellationToken);
        return person;
    }
}
