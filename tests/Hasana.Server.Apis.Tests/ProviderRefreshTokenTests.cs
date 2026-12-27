using System.Net;
using Hasana.Application.People;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Primitives;

namespace Hasana.Server.Apis.Tests;

public sealed class ProviderRefreshTokenTests(PostgresContainer postgres)
{
    private static readonly ProviderAccount HUDA = new("huda-at-provider", "huda@alnoor.example");
    private static readonly ProviderAccount SARA = new("sara-at-provider", "sara@alnoor.example");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Google_is_asked_at_every_sign_in_for_a_token_that_ends_the_session_once_it_is_revoked()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        server.Provider.IsGoogle = true;
        CookieContainer admin = await ConnectedAsync(server);
        CookieContainer first = new();
        CookieContainer second = new();
        await server.SignInThroughProviderAsync(first, SARA);
        await server.SignInThroughProviderAsync(second, SARA);

        Assert.True(await HasRefreshTokensAsync(server, admin));
        server.Clock.Advance(SessionRecheck.INTERVAL);
        Assert.NotNull((await server.Api<ISignInService>(first).GetStateAsync(Ct)).Person);
        Assert.NotNull((await server.Api<ISignInService>(second).GetStateAsync(Ct)).Person);
        server.Provider.Revoke(SARA.Subject);
        server.Clock.Advance(SessionRecheck.INTERVAL);

        Assert.Null((await server.Api<ISignInService>(first).GetStateAsync(Ct)).Person);
        Assert.Null((await server.Api<ISignInService>(second).GetStateAsync(Ct)).Person);
    }

    [Theory]
    [InlineData(false, "openid email profile groups")]
    [InlineData(true, "openid email profile offline_access")]
    public async Task Only_Google_gets_Googles_parameters(bool isEntra, string scope)
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        server.Provider.IsEntra = isEntra;
        CookieContainer admin = await ConnectedAsync(server);

        string address = await HasanaServer.StartProviderSignInAsync(server.Api<ISignInService>(new CookieContainer()));

        Dictionary<string, StringValues> query = QueryHelpers.ParseQuery(new Uri(address).Query);
        Assert.Equal(scope, query["scope"]);
        Assert.False(query.ContainsKey("access_type"));
        Assert.False(query.ContainsKey("prompt"));
        await server.SignInThroughProviderAsync(new CookieContainer(), SARA);
        Assert.True(await HasRefreshTokensAsync(server, admin));
    }

    [Fact]
    public async Task A_provider_that_lists_only_the_offline_access_scope_counts_as_giving_refresh_tokens_before_anyone_signs_in()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        server.Provider.IsEntra = true;

        Assert.True(await HasRefreshTokensAsync(server, await ConnectedAsync(server)));
    }

    [Fact]
    public async Task The_settings_follow_what_sign_ins_bring_when_the_provider_stops_and_starts_giving_refresh_tokens()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await ConnectedAsync(server);
        Assert.True(await HasRefreshTokensAsync(server, admin));

        server.Provider.ShouldWithholdRefreshTokens = true;
        await server.SignInThroughProviderAsync(new CookieContainer(), SARA);
        Assert.False(await HasRefreshTokensAsync(server, admin));

        server.Provider.ShouldWithholdRefreshTokens = false;
        await server.SignInThroughProviderAsync(new CookieContainer(), SARA);
        Assert.True(await HasRefreshTokensAsync(server, admin));
    }

    [Fact]
    public async Task One_active_person_without_a_refresh_token_is_enough_whoever_signs_in_after_them()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await ConnectedAsync(server);
        server.Provider.ShouldWithholdRefreshTokens = true;
        await server.SignInThroughProviderAsync(new CookieContainer(), SARA);
        server.Provider.ShouldWithholdRefreshTokens = false;
        await server.SignInThroughProviderAsync(new CookieContainer(), HUDA);

        Assert.False(await HasRefreshTokensAsync(server, admin));
        await SessionRecheckTests.DeactivateAsync(server.Api<IPersonService>(admin), SARA.Email);

        Assert.True(await HasRefreshTokensAsync(server, admin));
    }

    [Fact]
    public async Task After_a_change_of_issuer_a_person_without_a_refresh_token_counts_until_they_sign_in_again()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await ConnectedAsync(server);
        server.Provider.ShouldWithholdRefreshTokens = true;
        await server.SignInThroughProviderAsync(new CookieContainer(), SARA);

        Assert.False((await SignInProviderTests.ConnectAsync(server, admin)).Provider!.HasRefreshTokens);
        server.Provider.IsGoogle = true;

        Assert.False((await ConnectGoogleAsync(server, admin)).Provider!.HasRefreshTokens);
        server.Provider.ShouldWithholdRefreshTokens = false;
        await server.SignInThroughProviderAsync(new CookieContainer(), SARA);

        Assert.True(await HasRefreshTokensAsync(server, admin));
    }

    [Fact]
    public async Task A_refresh_token_of_another_issuer_says_nothing_of_the_new_one()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await ConnectedAsync(server);
        await server.SignInThroughProviderAsync(new CookieContainer(), SARA);
        server.Provider.IsGoogle = true;
        server.Provider.HasRefreshTokens = false;

        Assert.False((await ConnectGoogleAsync(server, admin)).Provider!.HasRefreshTokens);
    }

    [Fact]
    public async Task Signing_in_again_with_the_same_outcome_writes_nothing_to_the_person()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectedAsync(server);
        await server.SignInThroughProviderAsync(new CookieContainer(), SARA);
        string before = await RowVersionAsync(server);

        await server.SignInThroughProviderAsync(new CookieContainer(), SARA);

        Assert.Equal(before, await RowVersionAsync(server));
    }

    /// <summary>The browser of the workspace admin of <paramref name="server" />, set up with a password and with its provider connected.</summary>
    private static async Task<CookieContainer> ConnectedAsync(HasanaSession server)
    {
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        await (server.Provider.IsGoogle ? ConnectGoogleAsync(server, admin) : SignInProviderTests.ConnectAsync(server, admin));
        return admin;
    }

    /// <summary>Connects Google in place of the provider of <paramref name="server" /> as the workspace admin in <paramref name="admin" />.</summary>
    internal static Task<SignInProviderSettings> ReplaceWithGoogleAsync(HasanaSession server, CookieContainer admin)
    {
        server.Provider.IsGoogle = true;
        return ConnectGoogleAsync(server, admin);
    }

    private static Task<SignInProviderSettings> ConnectGoogleAsync(HasanaSession server, CookieContainer admin) =>
        server.Api<ISignInProviderService>(admin).ConnectAsync(SignInProviderTests.Form(form => form.Issuer = FakeSignInProvider.GOOGLE_ISSUER), Ct);

    private static async Task<bool> HasRefreshTokensAsync(HasanaSession server, CookieContainer admin) =>
        (await server.Api<ISignInProviderService>(admin).GetSettingsAsync(Ct)).Provider!.HasRefreshTokens;

    /// <summary>What PostgreSQL changes at every write to Sara's row.</summary>
    private static async Task<string> RowVersionAsync(HasanaSession server)
    {
        await using HasanaDbContext db = server.OpenDatabase();
        return await db.Database.SqlQuery<string>($"SELECT xmin::text AS \"Value\" FROM people WHERE email = {SARA.Email}").SingleAsync(Ct);
    }
}
