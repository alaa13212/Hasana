using Hasana.Application.Email;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.PasswordResets;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Email;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.SignIn;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.PasswordResets;

internal sealed class PasswordResetService(
    HasanaDbContext db,
    IPasswordLinkCompletion completion,
    IEmailSender sender,
    IEmailWriter writer,
    IEmailBranding branding,
    TimeProvider clock,
    ILogger<PasswordResetService> logger) : IPasswordResetService
{
    public async Task RequestAsync(PasswordResetRequest request, CancellationToken cancellationToken)
    {
        await db.RequirePasswordSignInOnAsync(cancellationToken);
        if (!sender.CanSend)
            throw new RefusedException(Refusal.EmailNotSetUp);

        RefusalRules.Enforce(request);
        string email = EmailAddress.Normalise(request.Email);
        SecretToken token = SecretToken.Create();
        Person? person = null;
        await db.ChangeTogetherAsync(async () => person = await KeepAsync(token, email, cancellationToken));
        if (person is null)
            return;

        EmailBrand brand = await branding.ReadAsync(cancellationToken);
        try
        {
            await sender.SendAsync(writer.PasswordReset(new PasswordResetEmail(person, token.Value, brand)), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Password reset email to PersonId={PersonId} failed", person.Id);
        }
    }

    public async Task<SavedPassword> ResetAsync(PasswordResetForm form, CancellationToken cancellationToken)
    {
        string hash = SecretToken.HashOf(form.Token);
        PasswordReset? reset = await db.PasswordResets.Include(candidate => candidate.Person)
            .SingleOrDefaultAsync(candidate => candidate.TokenHash == hash, cancellationToken);
        if (reset is null || reset.IsExpiredAt(clock.GetUtcNow()))
            throw new RefusedException(Refusal.InvalidPasswordResetLink);

        RefusalRules.Enforce(form);
        return await completion.TryCompleteAsync(reset, form.Password, cancellationToken)
               ?? throw new RefusedException(Refusal.InvalidPasswordResetLink);
    }

    /// <summary>Saves <paramref name="token" /> as the password reset of the person with <paramref name="email" /> and a password account; that person, or null with nothing saved when there is none.</summary>
    private async Task<Person?> KeepAsync(SecretToken token, string email, CancellationToken cancellationToken)
    {
        await db.HoldEmailAsync(email, cancellationToken);
        Person? person = await db.People.SingleOrDefaultAsync(candidate => candidate.Email == email && candidate.PasswordHash != null, cancellationToken);
        if (person is null)
            return null;

        PasswordReset reset = await db.PasswordResets.SingleOrDefaultAsync(candidate => candidate.PersonId == person.Id, cancellationToken)
                              ?? db.PasswordResets.Add(new PasswordReset { Person = person }).Entity;
        reset.TokenHash = token.Hash;
        reset.ExpiresAt = clock.GetUtcNow() + PasswordResetLink.LIFETIME;
        await db.SaveChangesAsync(cancellationToken);
        return person;
    }
}
