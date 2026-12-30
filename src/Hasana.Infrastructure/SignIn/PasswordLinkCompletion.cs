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
    IPersonAccess access,
    IPasswordSignIns passwordSignIns,
    IPasswordAttempts attempts,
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

        if (await TrySaveAsync(link, hasher.HashPassword(person, password), cancellationToken) is not { } used)
            return null;

        SessionSignIn? held = used.Held;
        bool isPasswordOpen = await passwordSignIns.AreOpenToAsync(person.Id, person.SessionVersion, cancellationToken);
        if (!isPasswordOpen && (held is null || held.Value.Method == SignInMethod.Password))
            return SavedPassword.ForProvider;

        if (isPasswordOpen && !person.HasAuthenticatorCode)
            await session.StartAsync(SignedInPerson.From(person), new SessionSignIn(SignInMethod.Password, person.SessionVersion));
        else if (held is { } signIn)
            await session.ContinueAsync(signIn.Version);
        else
            return SavedPassword.ForSignInWithCode;

        return SavedPassword.ForSessionHere;
    }

    /// <summary>Whether the admin <paramref name="link" /> needs is an active workspace admin, and its person's email is current when it needs that.</summary>
    public async Task<bool> IsUsableAsync(IPasswordLink link, CancellationToken cancellationToken)
    {
        if (link.NeededAdminId is { } adminId && !await db.People.Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).AnyAsync(admin => admin.Id == adminId, cancellationToken))
            return false;

        long personId = link.Person.Id;
        if (!link.IsCurrentEmailNeeded || !await db.People.Where(Person.HAS_OUTDATED_EMAIL).AnyAsync(candidate => candidate.Id == personId, cancellationToken))
            return true;

        logger.LogWarning("Password link refused for PersonId={PersonId}, the sign-in provider last gave another email than the one it was sent to", personId);
        return false;
    }

    /// <summary>Saves <paramref name="hash" /> and the use of <paramref name="link" />, and ends what it ends, while the person and the admin it needs are held; null, with nothing saved, when <see cref="IsUsableAsync" /> is not so, or another request used the link first.</summary>
    private async Task<UsedLink?> TrySaveAsync(IPasswordLink link, string hash, CancellationToken cancellationToken)
    {
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        Person person = link.Person;
        if (link.NeededAdminId is { } adminId)
        {
            if (link.ShouldEndOtherAccess)
                await db.HoldConnectingAsync(cancellationToken);

            await db.HoldPeopleForAsync(adminId, [person.Id], cancellationToken);
        }

        SessionSignIn? held;
        if (link.ShouldEndOtherAccess)
        {
            held = await access.EndElsewhereAsync(person.Id, cancellationToken);
            await db.Entry(person).ReloadAsync(cancellationToken);
            if (person.IsDeactivated)
                throw new RefusedException(Refusal.PersonDeactivated);
        }
        else
            held = await access.FindHereAsync(person.Id, cancellationToken);

        if (!await IsUsableAsync(link, cancellationToken))
            return null;

        person.PasswordHash = hash;
        db.Remove(link);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return null;
        }

        await attempts.ForgetAsync(person.Email, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new UsedLink(held);
    }

    /// <summary>A link that was used.</summary>
    /// <param name="Held">The sign-in of the live session its person has here, or null when they have none.</param>
    private sealed record UsedLink(SessionSignIn? Held);
}
