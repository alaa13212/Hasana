using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.AuthenticatorCodes;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.AuthenticatorCodes;

internal sealed class AuthenticatorCodeService(
    HasanaDbContext db,
    ICurrentSession session,
    IAuthenticatorCodeChecks checks,
    IOrganisationSecrets secrets,
    TimeProvider clock) : IAuthenticatorCodeService
{
    public async Task<AuthenticatorCodeStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        Person person = await GetPersonAsync(cancellationToken);
        return new AuthenticatorCodeStatus(person.HasPasswordAccount, person.HasAuthenticatorCode, await checks.ShouldAddAsync(person, cancellationToken));
    }

    public async Task<AuthenticatorSetup> StartSetupAsync(CancellationToken cancellationToken)
    {
        Person person = await GetPersonAsync(cancellationToken);
        RequirePasswordAccount(person);
        Organisation organisation = await db.Organisations.AsNoTracking().SingleAsync(cancellationToken);
        AuthenticatorSecret secret = AuthenticatorSecret.Create();
        return new AuthenticatorSetup(secret.Text, secret.AddressFor(organisation.Name, person.Email));
    }

    public async Task AddAsync(AddAuthenticatorCodeForm form, CancellationToken cancellationToken)
    {
        Person person = await GetPersonAsync(cancellationToken);
        RequirePasswordAccount(person);
        if (person.HasAuthenticatorCode)
            throw new RefusedException(Refusal.AuthenticatorCodeAlreadySet);

        string text = form.Secret.Trim();
        if (!AuthenticatorSecret.IsValid(text) || new AuthenticatorSecret(text).MatchingStep(form.Code.Trim(), clock.GetUtcNow()) is not { } step)
            throw new RefusedException(Refusal.WrongAuthenticatorCode);

        await checks.AcceptPasswordAsync(person, form.Password, cancellationToken);
        string sealedSecret = secrets.Encrypt(text);
        int added = await db.People
            .Where(candidate => candidate.Id == person.Id && candidate.EncryptedAuthenticatorSecret == null)
            .ExecuteUpdateAsync(update => update
                .SetProperty(candidate => candidate.EncryptedAuthenticatorSecret, sealedSecret)
                .SetProperty(candidate => candidate.AuthenticatorLastStep, step)
                .SetProperty(candidate => candidate.AuthenticatorFailedAttempts, 0)
                .SetProperty(candidate => candidate.AuthenticatorLockedUntil, (DateTimeOffset?)null), cancellationToken);
        if (added == 0)
            throw new RefusedException(Refusal.AuthenticatorCodeAlreadySet);
    }

    public async Task RemoveAsync(RemoveAuthenticatorCodeForm form, CancellationToken cancellationToken)
    {
        Person person = await GetPersonAsync(cancellationToken);
        await checks.AcceptAsync(person, form.Code, cancellationToken);
        person.EncryptedAuthenticatorSecret = null;
        person.AuthenticatorLastStep = null;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static void RequirePasswordAccount(Person person)
    {
        if (!person.HasPasswordAccount)
            throw new RefusedException(Refusal.NoPasswordAccount);
    }

    private async Task<Person> GetPersonAsync(CancellationToken cancellationToken) =>
        await db.People.SingleOrDefaultAsync(candidate => candidate.Id == session.PersonId, cancellationToken)
        ?? throw new RefusedException(Refusal.UnknownPerson);
}
