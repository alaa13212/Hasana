using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.AuthenticatorCodes;

internal sealed class AuthenticatorCodeGateCheck(HasanaDbContext db, ICurrentSession session, IAuthenticatorCodeChecks checks) : IAuthenticatorCodeGate
{
    private static readonly Func<HasanaDbContext, CancellationToken, Task<bool>> IS_CODE_REQUIRED =
        EF.CompileAsyncQuery((HasanaDbContext db, CancellationToken cancellationToken) =>
            db.Organisations.Any(organisation => organisation.IsAuthenticatorCodeRequired));

    public async Task<bool> MustAddAsync(CancellationToken cancellationToken)
    {
        if (!await IS_CODE_REQUIRED(db, cancellationToken))
            return false;

        Person person = await db.People.SingleOrDefaultAsync(candidate => candidate.Id == session.PersonId, cancellationToken)
                        ?? throw new RefusedException(Refusal.UnknownPerson);
        return await checks.ShouldAddAsync(person, cancellationToken);
    }
}
