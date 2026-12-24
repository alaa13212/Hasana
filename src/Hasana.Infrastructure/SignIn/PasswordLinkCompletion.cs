using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.SignIn;

/// <summary>The last step of an <see cref="IPasswordLink" />: sets the password, uses the link up and starts a session unless the person has an authenticator code.</summary>
internal sealed class PasswordLinkCompletion(
    HasanaDbContext db,
    IPasswordHasher<Person> hasher,
    ICurrentSession session) : IPasswordLinkCompletion
{
    /// <summary>
    ///     Sets <paramref name="password" />, removes the link and starts the session, unless the person has an authenticator code; false, with
    ///     nothing saved, when another request used the link first. Refuses with <see cref="Refusal.PasswordSignInOff" /> while password sign-in
    ///     is off, and with <see cref="Refusal.PersonDeactivated" /> for a deactivated person.
    /// </summary>
    public async Task<bool> TryCompleteAsync(IPasswordLink link, string password, CancellationToken cancellationToken)
    {
        await db.RequirePasswordSignInOnAsync(cancellationToken);
        Person person = link.Person;
        if (person.IsDeactivated)
            throw new RefusedException(Refusal.PersonDeactivated);

        person.PasswordHash = hasher.HashPassword(person, password);
        db.Remove(link);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }

        if (!person.HasAuthenticatorCode)
            await session.StartAsync(SignedInPerson.From(person), new SessionSignIn(SignInMethod.Password));

        return true;
    }
}
