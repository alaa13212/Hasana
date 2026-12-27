using Hasana.Application.Email;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.PasswordResets;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.SignIn;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.PasswordResets;

internal sealed class PasswordResetService(HasanaDbContext db, IPasswordLinkCompletion completion, IEmailSender sender, IPasswordResetQueue requests, TimeProvider clock) : IPasswordResetService
{
    public async Task RequestAsync(PasswordResetRequest request, CancellationToken cancellationToken)
    {
        await db.RequirePasswordSignInOnAsync(cancellationToken);
        if (!sender.CanSend)
            throw new RefusedException(Refusal.EmailNotSetUp);

        RefusalRules.Enforce(request);
        DateTimeOffset now = clock.GetUtcNow();
        await requests.EnqueueAsync(new SendPasswordReset(EmailAddress.Normalise(request.Email), now), now, cancellationToken);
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
}
