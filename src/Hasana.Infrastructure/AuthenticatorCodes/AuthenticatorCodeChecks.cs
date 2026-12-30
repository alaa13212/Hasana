using Hasana.Application.Refusals;
using Hasana.Domain.AuthenticatorCodes;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Secrets;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace Hasana.Infrastructure.AuthenticatorCodes;

internal sealed class AuthenticatorCodeChecks(
    HasanaDbContext db,
    IOrganisationSecrets secrets,
    IPasswordHasher<Person> hasher,
    TimeProvider clock) : IAuthenticatorCodeChecks
{
    private const int MAX_FAILED_ATTEMPTS = 5;
    private static readonly TimeSpan LOCK_TIME = TimeSpan.FromMinutes(15);

    public async Task AcceptAsync(Person person, string code, CancellationToken cancellationToken)
    {
        if (person.EncryptedAuthenticatorSecret is not { } sealedSecret)
            throw new RefusedException(Refusal.AuthenticatorCodeNotSet);

        await TakeAttemptAsync(person, Refusal.TooManyAuthenticatorCodeAttempts, cancellationToken);
        person.AuthenticatorLockedUntil = null;
        AuthenticatorSecret secret = new(secrets.Decrypt(sealedSecret, SecretPlace.AuthenticatorOf(person)));
        long? step = secret.MatchingStep(code.Trim(), clock.GetUtcNow());
        if (step is { } matched && await UseUpAsync(person, matched, cancellationToken))
            return;

        throw new RefusedException(Refusal.WrongAuthenticatorCode);
    }

    public async Task AcceptPasswordAsync(Person person, string password, CancellationToken cancellationToken)
    {
        if (person.PasswordHash is not { } hash)
            throw new RefusedException(Refusal.NoPasswordAccount);

        await TakeAttemptAsync(person, Refusal.TooManyPasswordAttempts, cancellationToken);
        if (hasher.VerifyHashedPassword(person, hash, password) == PasswordVerificationResult.Failed)
            throw new RefusedException(Refusal.WrongPassword);
    }

    public async Task AddAsync(Person person, CheckedAuthenticator authenticator, CancellationToken cancellationToken)
    {
        IQueryable<Person> unprotected = db.People.Where(candidate => candidate.Id == person.Id && candidate.EncryptedAuthenticatorSecret == null);
        IQueryable<Person> open = authenticator.IsPasswordChecked ? unprotected.Where(candidate => candidate.PasswordHash == person.PasswordHash) : unprotected;

        int added = await open.ExecuteUpdateAsync(
            update => UseUp(update.SetProperty(candidate => candidate.EncryptedAuthenticatorSecret, authenticator.EncryptedSecret), authenticator.Step),
            cancellationToken);
        if (added > 0)
            return;

        throw new RefusedException(await unprotected.AnyAsync(cancellationToken) ? Refusal.WrongPassword : Refusal.AuthenticatorCodeAlreadySet);
    }

    public Task RemoveAsync(long personId, CancellationToken cancellationToken) => db.People.Where(candidate => candidate.Id == personId).ExecuteUpdateAsync(update => update
        .SetProperty(candidate => candidate.EncryptedAuthenticatorSecret, (string?)null)
        .SetProperty(candidate => candidate.AuthenticatorLastStep, (long?)null)
        .SetProperty(candidate => candidate.AuthenticatorFailedAttempts, 0)
        .SetProperty(candidate => candidate.AuthenticatorLockedUntil, (DateTimeOffset?)null), cancellationToken);

    public async Task ReplacePasswordAsync(Person person, string hash, CancellationToken cancellationToken)
    {
        int replaced = await db.People.Where(candidate => candidate.Id == person.Id && candidate.PasswordHash == person.PasswordHash).ExecuteUpdateAsync(update => update
            .SetProperty(candidate => candidate.PasswordHash, hash)
            .SetProperty(candidate => candidate.AuthenticatorFailedAttempts, candidate => candidate.AuthenticatorFailedAttempts > 0 ? candidate.AuthenticatorFailedAttempts - 1 : 0)
            .SetProperty(candidate => candidate.AuthenticatorLockedUntil, (DateTimeOffset?)null), cancellationToken);
        if (replaced == 0)
            throw new RefusedException(Refusal.WrongPassword);
    }

    public async Task<bool> ShouldAddAsync(Person person, CancellationToken cancellationToken)
    {
        if (person.HasAuthenticatorCode || !person.HasPasswordAccount)
            return false;

        bool isRequired = await db.Organisations.AnyAsync(organisation => organisation.IsAuthenticatorCodeRequired, cancellationToken);
        SignInProvider? provider = await db.SignInProviders.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return person.MustAddAuthenticatorCode(isRequired, SignInProvider.IsPasswordSignInOn(provider));
    }

    /// <summary>Counts one more attempt as wrong until it proves right; refuses with <paramref name="tooMany" /> while the person is locked.</summary>
    private async Task TakeAttemptAsync(Person person, Refusal tooMany, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset lockedUntil = now + LOCK_TIME;
        int taken = await db.People
            .Where(candidate => candidate.Id == person.Id
                && (candidate.AuthenticatorFailedAttempts < MAX_FAILED_ATTEMPTS
                    || (candidate.AuthenticatorLockedUntil != null && candidate.AuthenticatorLockedUntil <= now)))
            .ExecuteUpdateAsync(update => update
                .SetProperty(candidate => candidate.AuthenticatorFailedAttempts,
                    candidate => candidate.AuthenticatorFailedAttempts < MAX_FAILED_ATTEMPTS ? candidate.AuthenticatorFailedAttempts + 1 : 1)
                .SetProperty(candidate => candidate.AuthenticatorLockedUntil,
                    candidate => candidate.AuthenticatorFailedAttempts == MAX_FAILED_ATTEMPTS - 1 ? lockedUntil : null), cancellationToken);
        if (taken == 0)
        {
            await GiveLockAnEndAsync(person, lockedUntil, cancellationToken);
            throw new RefusedException(tooMany);
        }
    }

    private async Task GiveLockAnEndAsync(Person person, DateTimeOffset lockedUntil, CancellationToken cancellationToken) => await db.People
        .Where(candidate => candidate.Id == person.Id && candidate.AuthenticatorFailedAttempts >= MAX_FAILED_ATTEMPTS && candidate.AuthenticatorLockedUntil == null)
        .ExecuteUpdateAsync(update => update.SetProperty(candidate => candidate.AuthenticatorLockedUntil, lockedUntil), cancellationToken);

    /// <summary>Marks the code of <paramref name="step" /> as used and starts the count of attempts again.</summary>
    private static void UseUp(UpdateSettersBuilder<Person> update, long step) => update
        .SetProperty(candidate => candidate.AuthenticatorLastStep, step)
        .SetProperty(candidate => candidate.AuthenticatorFailedAttempts, 0)
        .SetProperty(candidate => candidate.AuthenticatorLockedUntil, (DateTimeOffset?)null);

    private async Task<bool> UseUpAsync(Person person, long step, CancellationToken cancellationToken)
    {
        int used = await db.People
            .Where(candidate => candidate.Id == person.Id && (candidate.AuthenticatorLastStep == null || candidate.AuthenticatorLastStep < step))
            .ExecuteUpdateAsync(update => UseUp(update, step), cancellationToken);
        if (used == 0)
            return false;

        person.AuthenticatorLastStep = step;
        person.AuthenticatorFailedAttempts = 0;
        return true;
    }
}
