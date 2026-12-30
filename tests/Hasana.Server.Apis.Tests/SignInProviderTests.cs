using System.Net;
using System.Text.Json.Nodes;
using Hasana.Application.GitHub;
using Hasana.Application.Refusals;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Secrets;
using Hasana.Infrastructure.SignIn;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class SignInProviderTests(PostgresContainer postgres)
{
    private static readonly ProviderAccount HUDA = new("huda-at-provider", "huda@alnoor.example", Name: "Huda at the provider");
    private static readonly ProviderAccount SARA = new("sara-at-provider", "sara@alnoor.example", Name: "Sara Al-Qahtani");

    /// <summary>What a provider sends to break out of its line in the log, to hide text there and to fill the log.</summary>
    private static readonly string HOSTILE = "un\r\nsa\u001b[2Jfe\u009b\u202e" + new string('x', 10_000);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Connecting_the_provider_stores_its_client_secret_encrypted_with_the_install_key()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SetUpAsync(server);

        SignInProviderSettings settings = await ConnectAsync(server, admin);

        ConnectedProvider provider = settings.Provider!;
        Assert.Equal(FakeSignInProvider.ISSUER, provider.Issuer);
        Assert.Equal(FakeSignInProvider.CLIENT_ID, provider.ClientId);
        Assert.Equal(["alnoor.example", "alnoor.sa"], provider.AllowedDomains);
        Assert.True(provider.HasRefreshTokens);
        await using HasanaDbContext db = server.OpenDatabase();
        string stored = (await db.SignInProviders.SingleAsync(Ct)).EncryptedClientSecret;
        Assert.DoesNotContain(FakeSignInProvider.CLIENT_SECRET, stored);
        OrganisationSecrets secrets = new(new ConfigurationBuilder()
            .AddInMemoryCollection([new(OrganisationSecrets.KEY_SETTING, HasanaServer.SECRET_KEY)]).Build());
        Assert.Equal(FakeSignInProvider.CLIENT_SECRET, secrets.Decrypt(stored, SecretPlace.PROVIDER_CLIENT_SECRET));
    }

    [Fact]
    public async Task A_secret_kept_for_GitHub_is_never_sent_as_the_client_secret()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SetUpAsync(server);
        await ConnectAsync(server, admin);
        await server.Api<IGitHubService>(admin).SaveKeysAsync(GitHubTests.Keys(), Ct);
        await using HasanaDbContext db = server.OpenDatabase();
        string moved = (await db.GitHubConnections.SingleAsync(Ct)).PrivateKey;
        await db.SignInProviders.ExecuteUpdateAsync(set => set.SetProperty(provider => provider.EncryptedClientSecret, moved), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderSignInFailed, () => HasanaServer.StartProviderSignInAsync(server.Api<ISignInService>()));
    }

    [Fact]
    public async Task A_first_provider_sign_in_joins_the_person_with_that_verified_email_then_the_subject_is_the_link()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));

        SignedInPerson? first = await server.SignInThroughProviderAsync(new CookieContainer(), HUDA with { Email = "Huda@AlNoor.example" });
        SignedInPerson? later = await server.SignInThroughProviderAsync(new CookieContainer(), HUDA with { Email = "huda.harbi@alnoor.example" });

        Assert.Equal("Huda Al-Harbi", first?.Name);
        Assert.True(first?.IsWorkspaceAdmin);
        Assert.Equal(first, later);
        await using HasanaDbContext db = server.OpenDatabase();
        Assert.Equal(1, await db.People.CountAsync(Ct));
    }

    [Fact]
    public async Task A_verified_email_on_an_allowed_domain_that_nobody_has_joins_as_a_new_member()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));

        SignedInPerson? sara = await server.SignInThroughProviderAsync(new CookieContainer(), SARA with { Email = "sara@alnoor.sa" });

        Assert.Equal("Sara Al-Qahtani", sara?.Name);
        Assert.False(sara?.IsWorkspaceAdmin);
    }

    [Theory]
    [InlineData("  Sara\u001b[2J Al-\u009bQahtani\r\n", "Sara[2J Al-Qahtani")]
    [InlineData("\u001b\u0007 \u009b", "sara@alnoor.example")]
    public async Task A_new_member_gets_the_providers_name_without_control_characters_or_else_their_email(string given, string expected)
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));

        SignedInPerson? sara = await server.SignInThroughProviderAsync(new CookieContainer(), SARA with { Name = given });

        Assert.Equal(expected, sara?.Name);
    }

    [Fact]
    public async Task A_verified_email_sent_as_the_text_true_signs_in()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));
        server.Provider.ShouldSendEmailVerifiedAsText = true;

        Assert.Equal("Sara Al-Qahtani", (await server.SignInThroughProviderAsync(new CookieContainer(), SARA))?.Name);
    }

    [Theory]
    [InlineData("sara@alnoor.example", false, false, Refusal.ProviderEmailNotVerified)]
    [InlineData("sara@alnoor.example", false, true, Refusal.ProviderEmailNotVerified)]
    [InlineData("sa\u009bra@alnoor.example", true, false, Refusal.ProviderEmailNotVerified)]
    [InlineData("\"sa\u001bra\"@alnoor.example", true, false, Refusal.ProviderEmailNotVerified)]
    [InlineData("sara@outsider.example", true, false, Refusal.ProviderEmailNotAllowed)]
    [InlineData("sara@sub.alnoor.example", true, false, Refusal.ProviderEmailNotAllowed)]
    public async Task Only_verified_emails_on_listed_domains_sign_in_through_the_provider(string email, bool isVerified, bool isText, Refusal expected)
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));
        server.Provider.ShouldSendEmailVerifiedAsText = isText;
        CookieContainer browser = new();

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            server.SignInThroughProviderAsync(browser, SARA with { Email = email, IsEmailVerified = isVerified }));

        Assert.Equal(expected, refusal.Reason);
        Assert.Null((await server.Api<ISignInService>(browser).GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task Another_provider_account_with_a_linked_email_is_refused()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));
        await server.SignInThroughProviderAsync(new CookieContainer(), HUDA);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            server.SignInThroughProviderAsync(new CookieContainer(), HUDA with { Subject = "someone-else" }));

        Assert.Equal(Refusal.EmailLinkedToAnotherProviderAccount, refusal.Reason);
    }

    [Fact]
    public async Task The_providers_answer_signs_in_only_the_browser_that_started_once()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));
        CookieContainer browser = new();
        ISignInService signIn = server.Api<ISignInService>(browser);
        ProviderSignInFinish answer = server.Provider.SignIn(await HasanaServer.StartProviderSignInAsync(signIn), SARA);

        RefusedException elsewhere = await Assert.ThrowsAsync<RefusedException>(() =>
            server.Api<ISignInService>(new CookieContainer()).FinishProviderSignInAsync(answer, Ct));
        await signIn.FinishProviderSignInAsync(answer, Ct);
        RefusedException again = await Assert.ThrowsAsync<RefusedException>(() => signIn.FinishProviderSignInAsync(answer, Ct));

        Assert.Equal(Refusal.ProviderSignInFailed, elsewhere.Reason);
        Assert.Equal(Refusal.ProviderSignInFailed, again.Reason);
    }

    [Theory]
    [InlineData("/projects/1?task=1", "/projects/1?task=1")]
    [InlineData("https://elsewhere.example/projects/1", null)]
    [InlineData(null, null)]
    public async Task A_provider_sign_in_hands_back_the_page_asked_for_when_it_is_inside_Hasana(string? asked, string? handedBack)
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());
        string address = await signIn.StartProviderSignInAsync(new ProviderSignInStart { HasanaAddress = HasanaServer.BROWSER_ADDRESS, ReturnPath = asked }, Ct);

        FinishedProviderSignIn finished = await signIn.FinishProviderSignInAsync(server.Provider.SignIn(address, SARA), Ct);

        Assert.Equal(new FinishedProviderSignIn(null, handedBack), finished);
    }

    [Fact]
    public async Task A_page_asked_for_that_does_not_fit_in_a_cookie_is_dropped_and_the_sign_in_goes_on()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));
        CookieContainer browser = new();
        ISignInService signIn = server.Api<ISignInService>(browser);
        string asked = "/search?" + new string('&', ReturnPath.MAX_LENGTH - 10);
        Assert.Equal(asked, ReturnPath.Read(asked));

        string address = await signIn.StartProviderSignInAsync(new ProviderSignInStart { HasanaAddress = HasanaServer.BROWSER_ADDRESS, ReturnPath = asked }, Ct);

        Assert.Equal(new FinishedProviderSignIn(null), await signIn.FinishProviderSignInAsync(server.Provider.SignIn(address, SARA), Ct));
        Assert.NotNull((await signIn.GetStateAsync(Ct)).Person);
    }

    [Theory]
    [InlineData("forged state", null)]
    [InlineData(null, "access_denied")]
    public async Task A_forged_or_failed_answer_is_refused(string? state, string? error)
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());
        ProviderSignInFinish answer = server.Provider.SignIn(await HasanaServer.StartProviderSignInAsync(signIn), SARA);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            signIn.FinishProviderSignInAsync(answer with { State = state ?? answer.State, Error = error }, Ct));

        Assert.Equal(Refusal.ProviderSignInFailed, refusal.Reason);
    }

    [Fact]
    public async Task The_error_an_answer_brings_is_logged_clean_and_short()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await SetUpAsync(server);

        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderSignInFailed, () =>
            server.Api<ISignInService>(new CookieContainer()).FinishProviderSignInAsync(new ProviderSignInFinish { Error = HOSTILE }, Ct));

        AssertCleanAndShort(server.Log.Single("ProviderError="));
    }

    [Fact]
    public async Task What_an_ID_token_that_fails_its_checks_states_is_logged_clean_and_short()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));
        server.Provider.ChangeIdToken = token => token.Issuer = HOSTILE;

        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderSignInFailed, () => server.SignInThroughProviderAsync(new CookieContainer(), SARA));

        string logged = server.Log.Single("ID token failed its checks");
        AssertCleanAndShort(logged);
        Assert.Contains("SecurityTokenInvalidIssuerException", logged);
    }

    [Fact]
    public async Task What_the_token_endpoint_breaks_off_with_is_logged_clean_and_short()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));
        server.Provider.AnswerTokens = _ => throw new HttpRequestException($"invalid status line {HOSTILE}");

        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderSignInFailed, () => server.SignInThroughProviderAsync(new CookieContainer(), SARA));

        AssertCleanAndShort(server.Log.Single("token endpoint unreachable"));
    }

    [Fact]
    public async Task A_token_answer_in_an_unknown_charset_is_refused_and_logged_clean_and_short()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));
        StringContent content = new("{}");
        content.Headers.Remove("Content-Type");
        content.Headers.TryAddWithoutValidation("Content-Type", $"application/json; charset={new string('x', 3_000)}");
        server.Provider.AnswerTokens = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = content };

        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderSignInFailed, () => server.SignInThroughProviderAsync(new CookieContainer(), SARA));

        AssertCleanAndShort(server.Log.Single("token endpoint unreachable"));
    }

    [Fact]
    public async Task An_answer_more_than_10_minutes_after_the_start_is_refused()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());
        ProviderSignInFinish answer = server.Provider.SignIn(await HasanaServer.StartProviderSignInAsync(signIn), SARA);

        server.Clock.Advance(TimeSpan.FromMinutes(11));

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => signIn.FinishProviderSignInAsync(answer, Ct));
        Assert.Equal(Refusal.ProviderSignInFailed, refusal.Reason);
    }

    [Fact]
    public async Task An_answer_to_a_sign_in_begun_with_another_provider_is_refused_and_the_new_one_is_sent_nothing()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SetUpAsync(server);
        await ConnectAsync(server, admin);
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());
        ProviderSignInFinish answer = server.Provider.SignIn(await HasanaServer.StartProviderSignInAsync(signIn), SARA);
        await ProviderRefreshTokenTests.ReplaceWithGoogleAsync(server, admin);

        await AssertRefusedAskingNobodyAsync(server, () => signIn.FinishProviderSignInAsync(answer, Ct));
    }

    [Fact]
    public async Task An_answer_to_a_sign_in_with_no_record_of_its_provider_is_refused_and_nothing_is_sent()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));
        CookieContainer browser = new();
        ISignInService signIn = server.Api<ISignInService>(browser);
        ProviderSignInFinish answer = server.Provider.SignIn(await HasanaServer.StartProviderSignInAsync(signIn), SARA);
        ForgetIssuer(server, browser);

        await AssertRefusedAskingNobodyAsync(server, () => signIn.FinishProviderSignInAsync(answer, Ct));
    }

    [Fact]
    public async Task A_sign_in_under_way_finishes_after_the_same_provider_is_connected_again()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SetUpAsync(server);
        await ConnectAsync(server, admin);
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());
        ProviderSignInFinish answer = server.Provider.SignIn(await HasanaServer.StartProviderSignInAsync(signIn), SARA);

        await ConnectAsync(server, admin);
        await signIn.FinishProviderSignInAsync(answer, Ct);

        Assert.Equal(SARA.Name, (await signIn.GetStateAsync(Ct)).Person?.Name);
    }

    [Fact]
    public async Task Without_a_provider_provider_sign_in_is_refused_and_not_offered()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await SetUpAsync(server);
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => HasanaServer.StartProviderSignInAsync(signIn));

        Assert.Equal(Refusal.NoSignInProvider, refusal.Reason);
        SignInState state = await signIn.GetStateAsync(Ct);
        Assert.False(state.IsProviderConnected);
        Assert.True(state.IsPasswordSignInOn);
    }

    [Fact]
    public async Task Only_workspace_admins_see_or_connect_the_provider()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        await ConnectAsync(server, await SetUpAsync(server));
        CookieContainer sara = new();
        await server.SignInThroughProviderAsync(sara, SARA);
        ISignInProviderService settings = server.Api<ISignInProviderService>(sara);

        RefusedException looking = await Assert.ThrowsAsync<RefusedException>(() => settings.GetSettingsAsync(Ct));
        RefusedException connecting = await Assert.ThrowsAsync<RefusedException>(() => settings.ConnectAsync(Form(), Ct));

        Assert.Equal(Refusal.WorkspaceAdminsOnly, looking.Reason);
        Assert.Equal(Refusal.WorkspaceAdminsOnly, connecting.Reason);
    }

    [Fact]
    public async Task A_provider_whose_configuration_cannot_be_read_is_not_connected()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SetUpAsync(server);
        server.Provider.IsDown = true;

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => ConnectAsync(server, admin));

        Assert.Equal(Refusal.ProviderUnreachable, refusal.Reason);
        Assert.Null((await server.Api<ISignInProviderService>(admin).GetSettingsAsync(Ct)).Provider);
    }

    [Fact]
    public async Task A_provider_that_is_down_tells_a_signed_in_admin_what_to_check_and_everyone_else_to_try_later()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SetUpAsync(server);
        await ConnectAsync(server, admin);
        CookieContainer sara = new();
        await server.SignInThroughProviderAsync(sara, SARA);
        server.Clock.Advance(StartConfiguration.KEPT_FOR);
        server.Provider.IsDown = true;

        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderUnreachable, () => HasanaServer.StartProviderSignInAsync(server.Api<ISignInService>(admin)));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderNotAnswering, () => HasanaServer.StartProviderSignInAsync(server.Api<ISignInService>(new CookieContainer())));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderNotAnswering, () => HasanaServer.StartProviderSignInAsync(server.Api<ISignInService>(sara)));
    }

    [Fact]
    public async Task A_provider_that_states_another_issuer_is_not_connected()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SetUpAsync(server);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            server.Api<ISignInProviderService>(admin).ConnectAsync(Form(form => form.Issuer = "https://login.alnoor.example/tenant"), Ct));

        Assert.Equal(Refusal.ProviderUnreachable, refusal.Reason);
    }

    [Theory]
    [InlineData("http://login.alnoor.example/token")]
    [InlineData("/token")]
    [InlineData(null)]
    public async Task A_provider_that_names_no_https_token_endpoint_is_not_connected(string? tokenEndpoint)
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SetUpAsync(server);
        server.Provider.TokenEndpoint = tokenEndpoint;

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => ConnectAsync(server, admin));

        Assert.Equal(Refusal.ProviderUnreachable, refusal.Reason);
        Assert.Null((await server.Api<ISignInProviderService>(admin).GetSettingsAsync(Ct)).Provider);
    }

    [Fact]
    public async Task Another_issuer_or_a_token_endpoint_without_https_is_logged_clean_and_short()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SetUpAsync(server);

        server.Provider.AnswerConfiguration = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { issuer = HOSTILE }) };
        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderUnreachable, () => ConnectAsync(server, admin));
        server.Provider.AnswerConfiguration = null;
        server.Provider.TokenEndpoint = HOSTILE;
        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderUnreachable, () => ConnectAsync(server, admin));

        AssertCleanAndShort(server.Log.Single("StatedIssuer="));
        AssertCleanAndShort(server.Log.Single("TokenEndpoint="));
    }

    [Fact]
    public async Task A_configuration_that_cannot_be_read_is_logged_clean_and_short_with_the_cause()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SetUpAsync(server);

        server.Provider.AnswerConfiguration = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(HOSTILE) };
        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderUnreachable, () => ConnectAsync(server, admin));
        string unreadable = server.Log.Single("configuration unreadable");
        server.Provider.AnswerConfiguration = () => throw new HttpRequestException("no route to the provider");
        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderUnreachable, () => ConnectAsync(server, admin));

        AssertCleanAndShort(unreadable);
        Assert.Contains("JsonException", unreadable);
        AssertCleanAndShort(server.Log.Single("no route to the provider"));
    }

    [Theory]
    [InlineData("http://login.alnoor.example", "c", "s", "alnoor.example", Refusal.InvalidIssuer)]
    [InlineData(FakeSignInProvider.ISSUER, " ", "s", "alnoor.example", Refusal.MissingClientId)]
    [InlineData(FakeSignInProvider.ISSUER, "c", "", "alnoor.example", Refusal.MissingClientSecret)]
    [InlineData(FakeSignInProvider.ISSUER, "c", "s", "", Refusal.InvalidAllowedDomains)]
    [InlineData(FakeSignInProvider.ISSUER, "c", "s", "alnoor.example, localhost", Refusal.InvalidAllowedDomains)]
    public async Task An_incomplete_connection_is_refused(string issuer, string clientId, string secret, string domains, Refusal expected)
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SetUpAsync(server);
        SignInProviderForm form = new() { Issuer = issuer, ClientId = clientId, ClientSecret = secret, AllowedDomains = domains };

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => server.Api<ISignInProviderService>(admin).ConnectAsync(form, Ct));

        Assert.Equal(expected, refusal.Reason);
    }

    [Fact]
    public async Task Without_the_install_secret_key_no_provider_is_connected()
    {
        await using HasanaSession server = HasanaServer.Start(postgres, builder =>
        {
            HasanaServer.WebOnly(builder);
            builder.UseSetting(OrganisationSecrets.KEY_SETTING, string.Empty);
        });
        CookieContainer admin = await SetUpAsync(server);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => ConnectAsync(server, admin));

        Assert.Equal(Refusal.SecretKeyNotSet, refusal.Reason);
    }

    [Fact]
    public async Task Password_sign_in_turns_off_once_the_admin_has_signed_in_through_the_provider()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SetUpAsync(server);
        await ConnectAsync(server, admin);
        ISignInProviderService settings = server.Api<ISignInProviderService>(admin);
        Assert.False((await settings.GetSettingsAsync(Ct)).CanTurnPasswordSignInOff);

        RefusedException untried = await Assert.ThrowsAsync<RefusedException>(() => settings.SwitchPasswordSignInAsync(new PasswordSignInSwitch(), Ct));
        await server.SignInThroughProviderAsync(admin, HUDA);
        SignInProviderSettings off = await settings.SwitchPasswordSignInAsync(new PasswordSignInSwitch { IsOn = false }, Ct);

        Assert.Equal(Refusal.ProviderSignInNotTried, untried.Reason);
        Assert.False(off.IsPasswordSignInOn);
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());
        Assert.False((await signIn.GetStateAsync(Ct)).IsPasswordSignInOn);
        RefusedException password = await Assert.ThrowsAsync<RefusedException>(() => signIn.SignInAsync(AdminPassword(), Ct));
        Assert.Equal(Refusal.PasswordSignInOff, password.Reason);

        await settings.SwitchPasswordSignInAsync(new PasswordSignInSwitch { IsOn = true }, Ct);
        await signIn.SignInAsync(AdminPassword(), Ct);
        Assert.Equal("Huda Al-Harbi", (await signIn.GetStateAsync(Ct)).Person?.Name);
    }

    [Fact]
    public async Task Reconnecting_the_same_provider_keeps_everyone_linked()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SetUpAsync(server);
        await ConnectAsync(server, admin);
        await server.SignInThroughProviderAsync(admin, HUDA);
        ISignInProviderService settings = server.Api<ISignInProviderService>(admin);
        Assert.True((await settings.GetSettingsAsync(Ct)).CanTurnPasswordSignInOff);

        SignInProviderSettings same = await settings.ConnectAsync(Form(form => form.Issuer = FakeSignInProvider.ISSUER + "/"), Ct);

        Assert.True(same.CanTurnPasswordSignInOff);
    }

    [Fact]
    public async Task Setup_connects_the_provider_and_switches_the_first_admin_to_it()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer browser = new();

        SetupOutcome outcome = await server.Api<ISetupService>(browser).SetUpAsync(SetupWithProvider(), Ct);

        Assert.False(outcome.ShouldShowLeaverNotice);
        ISignInService signIn = server.Api<ISignInService>(browser);
        SignInState state = await signIn.GetStateAsync(Ct);
        Assert.True(state is { IsSetUp: true, IsProviderConnected: true });
        Assert.Null(state.Person);
        RefusedException password = await Assert.ThrowsAsync<RefusedException>(() => signIn.SignInAsync(AdminPassword(), Ct));
        Assert.Equal(Refusal.WrongEmailOrPassword, password.Reason);
        SignedInPerson? admin = await server.SignInThroughProviderAsync(browser, HUDA);
        Assert.Equal("Huda Al-Harbi", admin?.Name);
        Assert.True(admin?.IsWorkspaceAdmin);
    }

    [Fact]
    public async Task The_admin_setup_put_on_the_provider_is_signed_out_once_the_provider_ends_their_access()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer browser = new();
        await server.Api<ISetupService>(browser).SetUpAsync(SetupWithProvider(), Ct);
        await server.SignInThroughProviderAsync(browser, HUDA);

        server.Provider.Revoke(HUDA.Subject);
        server.Clock.Advance(SessionRecheck.INTERVAL);

        Assert.Null((await server.Api<ISignInService>(browser).GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task An_admin_whose_first_provider_sign_in_after_setup_fails_can_try_again()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer browser = new();
        await server.Api<ISetupService>(browser).SetUpAsync(SetupWithProvider(), Ct);
        ISignInService signIn = server.Api<ISignInService>(browser);
        ProviderSignInFinish answer = server.Provider.SignIn(await HasanaServer.StartProviderSignInAsync(signIn), HUDA);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            signIn.FinishProviderSignInAsync(new ProviderSignInFinish { State = answer.State, Error = "access_denied" }, Ct));

        Assert.Equal(Refusal.ProviderSignInFailed, refusal.Reason);
        Assert.True((await server.SignInThroughProviderAsync(browser, HUDA))?.IsWorkspaceAdmin);
    }

    [Fact]
    public async Task Setup_tells_the_admin_of_a_provider_without_refresh_tokens_that_deactivation_is_the_fast_path_for_leavers()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        server.Provider.HasRefreshTokens = false;
        CookieContainer browser = new();

        SetupOutcome outcome = await server.Api<ISetupService>(browser).SetUpAsync(SetupWithProvider(), Ct);

        Assert.True(outcome.ShouldShowLeaverNotice);
        await server.SignInThroughProviderAsync(browser, HUDA);
        Assert.False((await server.Api<ISignInProviderService>(browser).GetSettingsAsync(Ct)).Provider?.HasRefreshTokens);
    }

    [Fact]
    public async Task Setup_keeps_a_password_admin_beside_a_provider()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);

        await server.Api<ISetupService>().SetUpAsync(
            SetupWithProvider(form => (form.ShouldAdminUseProvider, form.Password) = (false, SetupTests.PASSWORD)), Ct);

        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());
        await signIn.SignInAsync(AdminPassword(), Ct);
        SignInState state = await signIn.GetStateAsync(Ct);
        Assert.True(state.IsProviderConnected);
        Assert.Equal("Huda Al-Harbi", state.Person?.Name);
    }

    [Theory]
    [InlineData(true, "outsider.example", Refusal.ProviderEmailNotAllowed)]
    [InlineData(false, "alnoor.example", Refusal.NoSignInProvider)]
    public async Task Setup_never_switches_the_first_admin_to_a_provider_they_cannot_sign_in_with(bool shouldConnect, string domains, Refusal expected)
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        ISetupService setup = server.Api<ISetupService>();

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            setup.SetUpAsync(SetupWithProvider(form => (form.ShouldConnectProvider, form.ProviderAllowedDomains) = (shouldConnect, domains)), Ct));

        Assert.Equal(expected, refusal.Reason);
        Assert.False((await server.Api<ISignInService>().GetStateAsync(Ct)).IsSetUp);
    }

    /// <summary>A browser in which the first workspace admin has set the install up with a password.</summary>
    internal static async Task<CookieContainer> SetUpAsync(HasanaSession server)
    {
        CookieContainer browser = new();
        await server.Api<ISetupService>(browser).SetUpAsync(SetupTests.Form(), Ct);
        return browser;
    }

    /// <summary>Connects the fake provider for alnoor.example and alnoor.sa as the workspace admin in <paramref name="admin" />.</summary>
    internal static Task<SignInProviderSettings> ConnectAsync(HasanaSession server, CookieContainer admin) =>
        server.Api<ISignInProviderService>(admin).ConnectAsync(Form(), Ct);

    /// <summary>Signs the workspace admin in <paramref name="admin" /> in through the connected provider and turns password sign-in off.</summary>
    internal static async Task TurnPasswordSignInOffAsync(HasanaSession server, CookieContainer admin)
    {
        await server.SignInThroughProviderAsync(admin, HUDA);
        await server.Api<ISignInProviderService>(admin).SwitchPasswordSignInAsync(new PasswordSignInSwitch { IsOn = false }, Ct);
    }

    /// <summary>Fails unless <paramref name="finish" /> is refused as a failed provider sign-in with nothing sent to the provider.</summary>
    private static async Task AssertRefusedAskingNobodyAsync(HasanaSession server, Func<Task> finish)
    {
        int requestCount = server.Provider.RequestCount;

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(finish);

        Assert.Equal(Refusal.ProviderSignInFailed, refusal.Reason);
        Assert.Equal(requestCount, server.Provider.RequestCount);
    }

    /// <summary>Removes the issuer from the sealed provider sign-in that <paramref name="browser" /> has under way.</summary>
    private static void ForgetIssuer(HasanaSession server, CookieContainer browser)
    {
        IDataProtector protector = server.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("Hasana.ProviderSignIn");
        Cookie cookie = browser.GetAllCookies().Single(candidate => candidate.Name == "hasana.provider-sign-in");
        JsonObject ticket = JsonNode.Parse(protector.Unprotect(cookie.Value))!.AsObject();
        Assert.True(ticket.Remove("Issuer"));
        cookie.Value = protector.Protect(ticket.ToJsonString());
    }

    /// <summary>Checks that <paramref name="logged" /> is one line of at most 2,000 characters with nothing hidden in it.</summary>
    private static void AssertCleanAndShort(string logged)
    {
        Assert.DoesNotContain(logged, character => char.IsControl(character) || character == '\u202e');
        Assert.InRange(logged.Length, 1, 2_000);
    }

    private static PasswordSignIn AdminPassword() => new() { Email = SetupTests.ADMIN_EMAIL, Password = SetupTests.PASSWORD };

    internal static SignInProviderForm Form(Action<SignInProviderForm>? change = null)
    {
        SignInProviderForm form = new()
        {
            Issuer = FakeSignInProvider.ISSUER,
            ClientId = FakeSignInProvider.CLIENT_ID,
            ClientSecret = FakeSignInProvider.CLIENT_SECRET,
            AllowedDomains = "AlNoor.example, @alnoor.sa",
        };
        change?.Invoke(form);
        return form;
    }

    /// <summary>The Setup page with the provider connected and the first admin switched to it, then changed by <paramref name="change" />.</summary>
    private static SetupForm SetupWithProvider(Action<SetupForm>? change = null) => SetupTests.Form(form =>
    {
        form.Password = string.Empty;
        form.ShouldConnectProvider = true;
        form.ProviderIssuer = FakeSignInProvider.ISSUER;
        form.ProviderClientId = FakeSignInProvider.CLIENT_ID;
        form.ProviderClientSecret = FakeSignInProvider.CLIENT_SECRET;
        form.ProviderAllowedDomains = "alnoor.example";
        form.ShouldAdminUseProvider = true;
        change?.Invoke(form);
    });
}
