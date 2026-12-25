using Hasana.Application.Push;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.SignIn;

/// <summary>The last step of an <see cref="IPasswordLink" />: sets the password, uses the link up, starts the count of wrong passwords again, ends what it ends and starts or keeps a session here where the person may have one.</summary>
internal sealed class PasswordLinkCompletion(
    HasanaDbContext db,
    IPasswordHasher<Person> hasher,
    ICurrentSession session,
    IPushHere push,
    IPasswordSignIns passwordSignIns,
    IPasswordAttempts attempts,
    TimeProvider clock,
    ILogger<PasswordLinkCompletion> logger) : IPasswordLinkCompletion
{
    /// <summary>
    ///     Sets <paramref name="password" />, removes the link, ends the person's other access when <see cref="IPasswordLink.ShouldEndOtherAccess" />
    ///     and starts a session here; a person with an authenticator code, or one <see cref="IPasswordSignIns" /> does not allow, only keeps the live session they have here. Null, with nothing saved, when another request used the link first, its <see cref="IPasswordLink.NeededAdminId" /> is no active workspace admin or it needs a current email the person no longer has.
    ///     Refuses with <see cref="Refusal.PasswordSignInOff" /> while password sign-in is off, and with <see cref="Refusal.PersonDeactivated" /> for a deactivated person.
    /// </summary>
    public async Task<SavedPassword?> TryCompleteAsync(IPasswordLink link, string password, CancellationToken cancellationToken)
    {
        await db.RequirePasswordSignInOnAsync(cancellationToken);
        Person person = link.Person;
        if (person.IsDeactivated)
            throw new RefusedException(Refusal.PersonDeactivated);

        SessionSignIn? held = await FindHeldHereAsync(person);
        if (link.ShouldEndOtherAccess)
            person.SessionVersion++;

        person.PasswordHash = hasher.HashPassword(person, password);
        db.Remove(link);
        if (!await TrySaveAsync(link, cancellationToken))
            return null;

        bool isPasswordOpen = await passwordSignIns.AreOpenToAsync(person.Id, person.SessionVersion, cancellationToken);
        if (!isPasswordOpen && (held is null || held.Value.Method == SignInMethod.Password))
            return SavedPassword.FOR_THE_PROVIDER;

        SessionSignIn? next = isPasswordOpen && !person.HasAuthenticatorCode ? new SessionSignIn(SignInMethod.Password, person.SessionVersion) : held;
        if (next is { } signIn)
            await session.StartAsync(SignedInPerson.From(person), signIn with { Version = person.SessionVersion });

        return SavedPassword.FOR_PASSWORD_SIGN_IN;
    }

    /// <summary>The sign-in of the live session <paramref name="person" /> already has here; null when they have none.</summary>
    private async Task<SessionSignIn?> FindHeldHereAsync(Person person)
    {
        if (session.PersonId != person.Id)
            return null;

        SessionSignIn signIn = await session.GetSignInAsync();
        return signIn.Version == person.SessionVersion ? signIn : null;
    }

    /// <summary>Ends the agent connections of the person with <paramref name="personId" />, and their codes no agent has used, while no connection is being made.</summary>
    private async Task EndAgentsAsync(long personId, CancellationToken cancellationToken)
    {
        await db.HoldConnectingAsync(cancellationToken);
        await db.AgentConnections.Where(connection => connection.PersonId == personId).EndAsync(clock.GetUtcNow(), cancellationToken);
        await db.AgentAuthorizationCodes.Where(code => code.PersonId == personId && code.ConnectionId == null).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>Saves the use of <paramref name="link" /> and ends what it ends, while the person and the admin it needs are held; false, with nothing saved, when that admin is no active workspace admin, the person's email is outdated and the link needs a current one, or another request used the link first.</summary>
    private async Task<bool> TrySaveAsync(IPasswordLink link, CancellationToken cancellationToken)
    {
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        long personId = link.Person.Id;
        if (link.ShouldEndOtherAccess)
        {
            await EndAgentsAsync(personId, cancellationToken);
            await db.HoldPersonAsync(personId, cancellationToken);
            await push.EndElsewhereAsync(personId, cancellationToken);
        }

        if (link.NeededAdminId is { } adminId)
        {
            await db.HoldPeopleForAsync(adminId, [personId], cancellationToken);
            if (!await db.People.Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).AnyAsync(person => person.Id == adminId, cancellationToken))
                return false;
        }

        if (link.IsCurrentEmailNeeded && await db.People.Where(Person.HAS_OUTDATED_EMAIL).AnyAsync(person => person.Id == personId, cancellationToken))
        {
            logger.LogWarning("Password link refused for PersonId={PersonId}, the sign-in provider last gave another email than the one it was sent to", personId);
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

        await attempts.ForgetAsync(link.Person.Email, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
