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
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.People;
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
    ICurrentPerson currentPerson,
    IChangeList changes,
    TimeProvider clock) : IAuthenticatorCodeService
{
    public async Task<AuthenticatorCodeStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        Person person = await GetPersonAsync(cancellationToken);
        SessionSignIn signIn = await session.GetSignInAsync();
        return AuthenticatorCodeStatus.From(person, new AskedOfPerson(await checks.ShouldAddAsync(person, cancellationToken), signIn.Method == SignInMethod.Password, IsCodeAsked(person, signIn)));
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
        SessionSignIn signIn = await session.GetSignInAsync();
        await db.RequireCurrentSignInAsync(person.Id, signIn, cancellationToken);
        if (IsCodeAsked(person, signIn))
        {
            await checks.AcceptAsync(person, form.Code, cancellationToken);
            await ChangeEndingAccessAsync(person, () => checks.RemoveAsync(person.Id, cancellationToken), cancellationToken);
            return;
        }

        if (!person.HasAuthenticatorCode)
            throw new RefusedException(Refusal.AuthenticatorCodeNotSet);

        await ChangeEndingAccessAsync(person, async () =>
        {
            await checks.RemoveAsync(person.Id, cancellationToken);
            changes.Add(person, OrganisationSettingChange.OfPerson(OrganisationSetting.AuthenticatorCode,
                new RecordedPersonChange(person.Name, RecordedPersonState.AuthenticatorCodeSet, RecordedPersonState.AuthenticatorCodeRemoved)));
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        }, cancellationToken);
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

    /// <summary>Whether <paramref name="person" /> gives their code to remove it, as all do but a workspace admin whose session came from an admin sign-in link.</summary>
    private static bool IsCodeAsked(Person person, SessionSignIn signIn) =>
        signIn.Method != SignInMethod.AdminSignInLink || person is not { IsWorkspaceAdmin: true, IsDeactivated: false };

    private static void RequirePasswordAccount(Person person)
    {
        if (!person.HasPasswordAccount)
            throw new RefusedException(Refusal.NoPasswordAccount);
    }

    private async Task<Person> GetPersonAsync(CancellationToken cancellationToken) =>
        await db.People.SingleOrDefaultAsync(candidate => candidate.Id == session.PersonId, cancellationToken)
        ?? throw new RefusedException(Refusal.UnknownPerson);
}
