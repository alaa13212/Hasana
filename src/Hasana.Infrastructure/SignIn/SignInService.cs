using Hasana.Application.Email;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.AuthenticatorCodes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.SignIn;

internal sealed class SignInService(
    HasanaDbContext db,
    IPasswordHasher<Person> hasher,
    ICurrentSession session,
    IEmailSender sender,
    IProviderSignIns providerSignIns,
    IAdminSignInLinkService adminSignInLinks,
    IAuthenticatorCodeChecks codeChecks,
    IPasswordSignIns passwordSignIns,
    IPasswordAttempts attempts) : ISignInService
{
    /// <summary>The hash a password is checked against when no password account has the email.</summary>
    private static readonly string NOBODY_HASH = new PasswordHasher<Person>().HashPassword(new Person(), nameof(NOBODY_HASH));

    public async Task<SignInState> GetStateAsync(CancellationToken cancellationToken)
    {
        bool isSetUp = await db.IsSetUpAsync(cancellationToken);
        SignInProvider? provider = await db.SignInProviders.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        Person? person = session.PersonId is { } id ? await db.People.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken) : null;
        return new SignInState(
            isSetUp,
            person is null ? null : SignedInPerson.From(person),
            sender.CanSend,
            SignInProvider.IsPasswordSignInOn(provider),
            provider is not null,
            person is not null && await codeChecks.ShouldAddAsync(person, cancellationToken),
            isSetUp && await db.ReadTeamSourceAsync(cancellationToken) == TeamSource.ProviderGroups);
    }

    public async Task SignInAsync(PasswordSignIn signIn, CancellationToken cancellationToken)
    {
        await db.RequirePasswordSignInOnAsync(cancellationToken);

        string email = EmailAddress.Normalise(signIn.Email);
        await attempts.TakeAsync(email, cancellationToken);
        Person? person = await db.People.SingleOrDefaultAsync(
            candidate => candidate.Email == email && candidate.PasswordHash != null, cancellationToken);
        PasswordVerificationResult result = hasher.VerifyHashedPassword(person ?? new Person(), person?.PasswordHash ?? NOBODY_HASH, signIn.Password);
        if (person is null || result == PasswordVerificationResult.Failed)
            throw new RefusedException(Refusal.WrongEmailOrPassword);

        await attempts.ForgetAsync(email, cancellationToken);
        if (person.IsDeactivated)
            throw new RefusedException(Refusal.PersonDeactivated);

        if (person.HasAuthenticatorCode)
        {
            if (string.IsNullOrWhiteSpace(signIn.Code))
                throw new RefusedException(Refusal.AuthenticatorCodeRequired);

            await codeChecks.AcceptAsync(person, signIn.Code, cancellationToken);
        }

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            await RehashAsync(person, signIn.Password, cancellationToken);

        if (!await passwordSignIns.AreOpenToAsync(person.Id, person.SessionVersion, cancellationToken))
            throw new RefusedException(Refusal.ProviderSignInNeeded);

        await session.StartAsync(SignedInPerson.From(person), new SessionSignIn(SignInMethod.Password, person.SessionVersion));
    }

    public Task SignOutAsync(CancellationToken cancellationToken) => session.EndAsync();

    public Task<string> StartProviderSignInAsync(ProviderSignInStart start, CancellationToken cancellationToken) =>
        providerSignIns.StartAsync(start, null, cancellationToken);

    public Task<FinishedProviderSignIn> FinishProviderSignInAsync(ProviderSignInFinish finish, CancellationToken cancellationToken) =>
        providerSignIns.FinishAsync(finish, cancellationToken);

    public Task SignInWithAdminSignInLinkAsync(OpenedAdminSignInLink link, CancellationToken cancellationToken) =>
        adminSignInLinks.SignInAsync(link.Token, cancellationToken);

    /// <summary>Hashes <paramref name="password" /> afresh for <paramref name="person" />, unless the password it was checked against was replaced meanwhile.</summary>
    private async Task RehashAsync(Person person, string password, CancellationToken cancellationToken)
    {
        string fresh = hasher.HashPassword(person, password);
        await db.People.Where(candidate => candidate.Id == person.Id && candidate.PasswordHash == person.PasswordHash)
            .ExecuteUpdateAsync(update => update.SetProperty(candidate => candidate.PasswordHash, fresh), cancellationToken);
    }
}
