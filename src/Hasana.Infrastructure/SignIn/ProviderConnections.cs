using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Connects the organisation's sign-in provider and opens it for sign-in.</summary>
internal sealed class ProviderConnections(
    HasanaDbContext db,
    IProviderClient client,
    IStartConfiguration startConfiguration,
    IOrganisationSecrets secrets,
    TimeProvider clock,
    ILogger<ProviderConnections> logger) : IProviderConnections
{
    /// <summary>The connected provider, or null when none is.</summary>
    public Task<SignInProvider?> FindAsync(CancellationToken cancellationToken) =>
        db.SignInProviders.SingleOrDefaultAsync(cancellationToken);

    /// <summary>
    ///     Checks <paramref name="form" />, reads the provider's configuration and records the connection in the context,
    ///     unsaved, holding it in the open transaction. A provider with another issuer than the one before, connected or disconnected, unlinks every person, who joins again by verified email.
    /// </summary>
    public async Task<SignInProvider> ConnectAsync(SignInProviderForm form, CancellationToken cancellationToken)
    {
        form.Connected = Describe(await db.SignInProviders.AsNoTracking().SingleOrDefaultAsync(cancellationToken));
        RefusalRules.Enforce(form);

        string? newSecret = form.IsSecretKept ? null : secrets.Encrypt(form.ClientSecret.Trim(), SecretPlace.PROVIDER_CLIENT_SECRET);
        OpenIdConnectConfiguration configuration = await client.DiscoverAsync(form.Issuer, cancellationToken);
        await db.HoldSignInProviderAsync(cancellationToken);
        SignInProvider? provider = await FindAsync(cancellationToken);
        form.Connected = Describe(provider);
        if (newSecret is null && !form.IsSecretKept)
            throw new RefusedException(Refusal.MissingClientSecret);

        string? linkedIssuer = provider?.Issuer ?? await db.Organisations.Select(organisation => organisation.DisconnectedIssuer).SingleOrDefaultAsync(cancellationToken);
        if (linkedIssuer is not null && linkedIssuer != configuration.Issuer)
            await UnlinkEveryoneAsync(cancellationToken);

        if (provider is null)
        {
            provider = new SignInProvider();
            db.SignInProviders.Add(provider);
        }

        provider.Issuer = configuration.Issuer;
        provider.ClientId = form.ClientId.Trim();
        provider.EncryptedClientSecret = newSecret ?? provider.EncryptedClientSecret;
        provider.AllowedDomains = EmailDomain.ParseList(form.AllowedDomains).ToArray();
        provider.HasListedRefreshTokens = ProviderClient.OffersRefreshTokens(configuration);
        provider.ConnectedAt = clock.GetUtcNow();
        return provider;
    }

    /// <summary>
    ///     Reads the connected provider's configuration afresh and decrypts its client secret, ready to sign people in;
    ///     refuses with <see cref="Refusal.NoSignInProvider" /> when none is connected and with <see cref="Refusal.ProviderSignInFailed" />
    ///     when the secret cannot be read.
    /// </summary>
    public async Task<OpenedProvider> OpenAsync(CancellationToken cancellationToken) => await OpenAsync(await RequireAsync(cancellationToken), cancellationToken);

    /// <summary>Opens <paramref name="provider" />, as <see cref="FindAsync" /> found it, as <see cref="OpenAsync(CancellationToken)" /> opens the connected one.</summary>
    public Task<OpenedProvider> OpenAsync(SignInProvider provider, CancellationToken cancellationToken) => OpenWithAsync(provider, client.DiscoverAsync, cancellationToken);

    /// <summary>
    ///     Opens the connected provider as <see cref="OpenAsync(CancellationToken)" /> does, with the configuration of <see cref="IStartConfiguration" />,
    ///     to send a browser there.
    /// </summary>
    public async Task<OpenedProvider> OpenForStartAsync(CancellationToken cancellationToken) =>
        await OpenWithAsync(await RequireAsync(cancellationToken), startConfiguration.ReadAsync, cancellationToken);

    private static ConnectedProvider? Describe(SignInProvider? provider) => provider is null ? null : ConnectedProvider.From(provider, provider.HasListedRefreshTokens);

    private async Task UnlinkEveryoneAsync(CancellationToken cancellationToken)
    {
        await db.People.Where(person => person.ProviderSubject != null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(person => person.ProviderSubject, (string?)null)
                .SetProperty(person => person.ProviderEmail, (string?)null)
                .SetProperty(person => person.DidProviderGiveRefreshToken, person => person.DidProviderGiveRefreshToken == true ? null : person.DidProviderGiveRefreshToken), cancellationToken);
        await db.LastProviderGroups.ExecuteDeleteAsync(cancellationToken);
    }

    private async Task<SignInProvider> RequireAsync(CancellationToken cancellationToken) =>
        await FindAsync(cancellationToken) ?? throw new RefusedException(Refusal.NoSignInProvider);

    private async Task<OpenedProvider> OpenWithAsync(SignInProvider provider, Func<string, CancellationToken, Task<OpenIdConnectConfiguration>> readConfiguration, CancellationToken cancellationToken)
    {
        string secret = SecretOf(provider);
        return new OpenedProvider(provider, await readConfiguration(provider.Issuer, cancellationToken), secret);
    }

    private string SecretOf(SignInProvider provider)
    {
        try
        {
            return secrets.Decrypt(provider.EncryptedClientSecret, SecretPlace.PROVIDER_CLIENT_SECRET);
        }
        catch (Exception exception) when (UnreadableSecrets.Match(exception))
        {
            logger.LogError(exception, "Sign-in provider client secret cannot be decrypted for Issuer={Issuer}. Check Hasana__SecretKey or connect the provider again.", provider.Issuer);
            throw new ProviderFailingException(Refusal.ProviderSignInFailed);
        }
    }
}
