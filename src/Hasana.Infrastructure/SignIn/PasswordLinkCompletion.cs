using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Infrastructure.SignIn;

/// <summary>The last step of an <see cref="IPasswordLink" />: sets the password, uses the link up and starts a session unless the person has an authenticator code.</summary>
internal sealed class PasswordLinkCompletion(
    HasanaDbContext db,
    IPasswordHasher<Person> hasher,
    ICurrentSession session) : IPasswordLinkCompletion
{
    /// <summary>
    ///     Sets <paramref name="password" />, removes the link and starts the session, unless the person has an authenticator code; false, with
    ///     nothing saved, when another request used the link first or its <see cref="IPasswordLink.NeededAdminId" /> is no active workspace admin.
    ///     Refuses with <see cref="Refusal.PasswordSignInOff" /> while password sign-in is off, and with <see cref="Refusal.PersonDeactivated" /> for a deactivated person.
    /// </summary>
    public async Task<bool> TryCompleteAsync(IPasswordLink link, string password, CancellationToken cancellationToken)
    {
        await db.RequirePasswordSignInOnAsync(cancellationToken);
        Person person = link.Person;
        if (person.IsDeactivated)
            throw new RefusedException(Refusal.PersonDeactivated);

        person.PasswordHash = hasher.HashPassword(person, password);
        db.Remove(link);
        if (!await TrySaveAsync(link, cancellationToken))
            return false;

        if (!person.HasAuthenticatorCode)
            await session.StartAsync(SignedInPerson.From(person), new SessionSignIn(SignInMethod.Password));

        return true;
    }

    /// <summary>Saves the use of <paramref name="link" /> while the admin it needs is held; false, with nothing saved, when they are no active workspace admin or another request used the link first.</summary>
    private async Task<bool> TrySaveAsync(IPasswordLink link, CancellationToken cancellationToken)
    {
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (link.NeededAdminId is { } adminId)
        {
            await db.HoldPeopleForAsync(adminId, [link.Person.Id], cancellationToken);
            if (!await db.People.Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).AnyAsync(person => person.Id == adminId, cancellationToken))
                return false;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
