using System.Net;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.SignIn;

namespace Hasana.Server.Apis.Tests;

/// <summary>When the sign-in provider is saved without typing its client secret again.</summary>
public sealed class KeptClientSecretTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HasanaSession _server = null!;
    private CookieContainer _admin = null!;

    public async ValueTask InitializeAsync()
    {
        _server = HasanaServer.Start(postgres);
        _admin = await SignInProviderTests.SetUpAsync(_server);
    }

    public async ValueTask DisposeAsync() => await _server.DisposeAsync();

    [Fact]
    public async Task An_empty_secret_keeps_the_stored_one_while_the_domains_change()
    {
        await SignInProviderTests.ConnectAsync(_server, _admin);

        SignInProviderSettings settings = await SaveAsync(form => form.AllowedDomains = "alnoor.sa");
        await SaveAsync(form => form.AllowedDomains = "alnoor.sa");

        Assert.Equal(["alnoor.sa"], settings.Provider!.AllowedDomains);
        Assert.NotNull(await _server.SignInThroughProviderAsync(new CookieContainer(), new ProviderAccount("sara-at-provider", "sara@alnoor.sa")));
        Assert.Equal(2, (await _server.Api<IOrganisationSettingsService>(_admin).GetChangesAsync(Ct)).Count);
    }

    [Fact]
    public async Task Another_issuer_or_client_id_needs_the_secret_and_asks_no_address()
    {
        await SignInProviderTests.ConnectAsync(_server, _admin);
        int requests = _server.Provider.RequestCount;

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingClientSecret, () => SaveAsync(form => form.Issuer = FakeSignInProvider.GOOGLE_ISSUER));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingClientSecret, () => SaveAsync(form => form.ClientId = "another"));

        Assert.Equal(requests, _server.Provider.RequestCount);
    }

    [Fact]
    public async Task A_first_connection_needs_the_secret() =>
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingClientSecret, () => SaveAsync(_ => { }));

    /// <summary>Saves the fake provider with no secret typed, changed by <paramref name="change" />.</summary>
    private Task<SignInProviderSettings> SaveAsync(Action<SignInProviderForm> change) => _server.Api<ISignInProviderService>(_admin).ConnectAsync(SignInProviderTests.Form(form =>
    {
        form.ClientSecret = string.Empty;
        change(form);
    }), Ct);
}
