using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Connects the organisation's sign-in provider and opens it for sign-in.</summary>
internal sealed class ProviderConnections(HasanaDbContext db, IProviderClient client, IOrganisationSecrets secrets, TimeProvider clock) : IProviderConnections
{
    /// <summary>The connected provider, or null when none is.</summary>
    public Task<SignInProvider?> FindAsync(CancellationToken cancellationToken) =>
        db.SignInProviders.SingleOrDefaultAsync(cancellationToken);

    /// <summary>
    ///     Checks <paramref name="form" />, reads the provider's configuration and records the connection in the context,
    ///     unsaved, holding it in the open transaction. A provider with another issuer unlinks every person, who joins again by verified email.
    /// </summary>
    public async Task<SignInProvider> ConnectAsync(SignInProviderForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);

        string encryptedSecret = secrets.Encrypt(form.ClientSecret.Trim());
        OpenIdConnectConfiguration configuration = await client.DiscoverAsync(form.Issuer, cancellationToken);
        await db.HoldSignInProviderAsync(cancellationToken);
        SignInProvider? provider = await FindAsync(cancellationToken);
        if (provider is null)
        {
            provider = new SignInProvider();
            db.SignInProviders.Add(provider);
        }
        else if (provider.Issuer != configuration.Issuer)
        {
            await db.People.Where(person => person.ProviderSubject != null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(person => person.ProviderSubject, (string?)null).SetProperty(person => person.ProviderEmail, (string?)null), cancellationToken);
        }

        provider.Issuer = configuration.Issuer;
        provider.ClientId = form.ClientId.Trim();
        provider.EncryptedClientSecret = encryptedSecret;
        provider.AllowedDomains = EmailDomain.ParseList(form.AllowedDomains).ToArray();
        provider.HasRefreshTokens = ProviderClient.OffersRefreshTokens(configuration);
        provider.ConnectedAt = clock.GetUtcNow();
        return provider;
    }

    /// <summary>
    ///     Reads the connected provider's configuration afresh and decrypts its client secret, ready to sign people in;
    ///     refuses with <see cref="Refusal.NoSignInProvider" /> when none is connected.
    /// </summary>
    public async Task<OpenedProvider> OpenAsync(CancellationToken cancellationToken)
    {
        SignInProvider provider = await FindAsync(cancellationToken) ?? throw new RefusedException(Refusal.NoSignInProvider);
        OpenIdConnectConfiguration configuration = await client.DiscoverAsync(provider.Issuer, cancellationToken);
        return new OpenedProvider(provider, configuration, secrets.Decrypt(provider.EncryptedClientSecret));
    }
}
