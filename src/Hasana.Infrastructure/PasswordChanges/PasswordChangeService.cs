using Hasana.Application.PasswordChanges;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.People;
using Hasana.Infrastructure.AuthenticatorCodes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.SignIn;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.PasswordChanges;

internal sealed class PasswordChangeService(
    HasanaDbContext db,
    ICurrentSession session,
    IPasswordHasher<Person> hasher,
    IAuthenticatorCodeChecks checks,
    IPersonAccess access,
    IPasswordAttempts attempts) : IPasswordChangeService
{
    public async Task ChangeAsync(PasswordChangeForm form, CancellationToken cancellationToken)
    {
        await db.RequirePasswordSignInOnAsync(cancellationToken);
        long me = session.RequirePersonId();
        Person person = await db.People.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == me, cancellationToken) ?? throw new RefusedException(Refusal.UnknownPerson);
        if (!person.HasPasswordAccount)
            throw new RefusedException(Refusal.NoPasswordAccount);

        await db.RequireCurrentSignInAsync(me, await session.GetSignInAsync(), cancellationToken);
        RefusalRules.Enforce(form);
        await checks.AcceptPasswordAsync(person, form.CurrentPassword, cancellationToken);
        string hash = hasher.HashPassword(person, form.Password);
        SessionSignIn here = default;
        await db.ChangeTogetherAsync(async () =>
        {
            here = await access.EndElsewhereAsync(me, cancellationToken) ?? throw new RefusedException(Refusal.SessionEndedBySecurityChange);
            await checks.ReplacePasswordAsync(person, hash, cancellationToken);
            await db.PasswordResets.Where(reset => reset.PersonId == me).ExecuteDeleteAsync(cancellationToken);
            await attempts.ForgetAsync(person.Email, cancellationToken);
        });
        await session.ContinueAsync(here.Version);
    }
}
