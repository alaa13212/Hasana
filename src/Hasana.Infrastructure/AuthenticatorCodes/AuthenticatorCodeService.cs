using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.AuthenticatorCodes;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Secrets;
using Hasana.Infrastructure.SignIn;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.AuthenticatorCodes;

internal sealed class AuthenticatorCodeService(
    HasanaDbContext db,
    ICurrentSession session,
    IAuthenticatorCodeChecks checks,
    IPersonAccess access,
    IOrganisationSecrets secrets,
    TimeProvider clock) : IAuthenticatorCodeService
{
    public async Task<AuthenticatorCodeStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        Person person = await GetPersonAsync(cancellationToken);
        return new AuthenticatorCodeStatus(person.HasPasswordAccount, person.HasAuthenticatorCode, await checks.ShouldAddAsync(person, cancellationToken), await IsPasswordAskedAsync());
    }

    public async Task<AuthenticatorSetup> StartSetupAsync(CancellationToken cancellationToken)
    {
        Person person = await GetPersonAsync(cancellationToken);
        RequirePasswordAccount(person);
        Organisation organisation = await db.Organisations.AsNoTracking().SingleAsync(cancellationToken);
        AuthenticatorSecret secret = AuthenticatorSecret.Create();
        string address = secret.AddressFor(organisation.Name, person.Email);
        return new AuthenticatorSetup(secret.Text, address, address.ToQrCode());
    }

    public async Task AddAsync(AddAuthenticatorCodeForm form, CancellationToken cancellationToken)
    {
        Person person = await GetPersonAsync(cancellationToken);
        RequirePasswordAccount(person);
        SessionSignIn signIn = await session.GetSignInAsync();
        await db.RequireCurrentSignInAsync(person.Id, signIn, cancellationToken);
        form.IsPasswordAsked = signIn.Method == SignInMethod.Password;
        RefusalRules.Enforce(form);
        if (person.HasAuthenticatorCode)
            throw new RefusedException(Refusal.AuthenticatorCodeAlreadySet);

        string text = form.Secret.Trim();
        if (!AuthenticatorSecret.IsValid(text) || new AuthenticatorSecret(text).MatchingStep(form.Code.Trim(), clock.GetUtcNow()) is not { } step)
            throw new RefusedException(Refusal.WrongAuthenticatorCode);

        if (form.IsPasswordAsked)
            await checks.AcceptPasswordAsync(person, form.Password, cancellationToken);

        CheckedAuthenticator authenticator = new(secrets.Encrypt(text, SecretPlace.AuthenticatorOf(person)), step, form.IsPasswordAsked);
        await ChangeEndingAccessAsync(person, () => checks.AddAsync(person, authenticator, cancellationToken), cancellationToken);
    }

    public async Task RemoveAsync(RemoveAuthenticatorCodeForm form, CancellationToken cancellationToken)
    {
        Person person = await GetPersonAsync(cancellationToken);
        await db.RequireCurrentSignInAsync(person.Id, await session.GetSignInAsync(), cancellationToken);
        await checks.AcceptAsync(person, form.Code, cancellationToken);
        await ChangeEndingAccessAsync(person, () => db.People.Where(candidate => candidate.Id == person.Id).ExecuteUpdateAsync(update => update
            .SetProperty(candidate => candidate.EncryptedAuthenticatorSecret, (string?)null)
            .SetProperty(candidate => candidate.AuthenticatorLastStep, (long?)null), cancellationToken), cancellationToken);
    }

    /// <summary>
    ///     Makes <paramref name="change" /> to the authenticator code of <paramref name="person" /> and ends their other access in one transaction, then goes on with
    ///     the session here; refuses, with nothing changed, when the session ended since <paramref name="person" /> was read.
    /// </summary>
    private async Task ChangeEndingAccessAsync(Person person, Func<Task> change, CancellationToken cancellationToken)
    {
        SessionSignIn here = default;
        await db.ChangeTogetherAsync(async () =>
        {
            here = await access.EndElsewhereAsync(person.Id, cancellationToken) ?? throw new RefusedException(await FindEndedByAsync(person, cancellationToken));
            await change();
        });
        await session.ContinueAsync(here.Version);
    }

    /// <summary>What to refuse with once the session ended since <paramref name="person" /> was read: that their code was added or removed meanwhile, or else that the session ended.</summary>
    private async Task<Refusal> FindEndedByAsync(Person person, CancellationToken cancellationToken)
    {
        bool hasCode = await db.People.AnyAsync(candidate => candidate.Id == person.Id && candidate.EncryptedAuthenticatorSecret != null, cancellationToken);
        if (hasCode == person.HasAuthenticatorCode)
            return Refusal.SessionEndedBySecurityChange;

        return hasCode ? Refusal.AuthenticatorCodeAlreadySet : Refusal.AuthenticatorCodeNotSet;
    }

    /// <summary>Whether the session was started with a password, which adding a code then asks for again.</summary>
    private async Task<bool> IsPasswordAskedAsync() => (await session.GetSignInAsync()).Method == SignInMethod.Password;

    private static void RequirePasswordAccount(Person person)
    {
        if (!person.HasPasswordAccount)
            throw new RefusedException(Refusal.NoPasswordAccount);
    }

    private async Task<Person> GetPersonAsync(CancellationToken cancellationToken) =>
        await db.People.SingleOrDefaultAsync(candidate => candidate.Id == session.PersonId, cancellationToken)
        ?? throw new RefusedException(Refusal.UnknownPerson);
}
