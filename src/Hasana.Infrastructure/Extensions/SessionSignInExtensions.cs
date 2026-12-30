using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class SessionSignInExtensions
{
    /// <summary>
    ///     Refuses with <see cref="Refusal.SessionEndedBySecurityChange" /> when the person with <paramref name="personId" /> had their
    ///     password reset or changed, or an authenticator code added or removed, since <paramref name="signIn" />.
    /// </summary>
    public static async Task RequireCurrentSignInAsync(this HasanaDbContext db, long personId, SessionSignIn signIn, CancellationToken cancellationToken)
    {
        if (!await db.People.AnyAsync(person => person.Id == personId && person.SessionVersion == signIn.Version, cancellationToken))
            throw new RefusedException(Refusal.SessionEndedBySecurityChange);
    }
}
