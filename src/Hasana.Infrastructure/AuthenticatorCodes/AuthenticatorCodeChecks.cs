using Hasana.Application.Refusals;
using Hasana.Domain.AuthenticatorCodes;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.AuthenticatorCodes;

internal sealed class AuthenticatorCodeChecks(HasanaDbContext db, IOrganisationSecrets secrets, TimeProvider clock) : IAuthenticatorCodeChecks
{
    public async Task AcceptAsync(Person person, string code, CancellationToken cancellationToken)
    {
        if (person.EncryptedAuthenticatorSecret is not { } sealedSecret)
            throw new RefusedException(Refusal.AuthenticatorCodeNotSet);

        AuthenticatorSecret secret = new(secrets.Decrypt(sealedSecret));
        long step = secret.MatchingStep(code.Trim(), clock.GetUtcNow()) ?? throw new RefusedException(Refusal.WrongAuthenticatorCode);
        int used = await db.People
            .Where(candidate => candidate.Id == person.Id && (candidate.AuthenticatorLastStep == null || candidate.AuthenticatorLastStep < step))
            .ExecuteUpdateAsync(update => update.SetProperty(candidate => candidate.AuthenticatorLastStep, step), cancellationToken);
        if (used == 0)
            throw new RefusedException(Refusal.WrongAuthenticatorCode);

        person.AuthenticatorLastStep = step;
    }

    public async Task<bool> ShouldAddAsync(Person person, CancellationToken cancellationToken)
    {
        if (person.HasAuthenticatorCode || !person.HasPasswordAccount)
            return false;

        bool isRequired = await db.Organisations.AnyAsync(organisation => organisation.IsAuthenticatorCodeRequired, cancellationToken);
        SignInProvider? provider = await db.SignInProviders.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return person.MustAddAuthenticatorCode(isRequired, SignInProvider.IsPasswordSignInOn(provider));
    }
}
