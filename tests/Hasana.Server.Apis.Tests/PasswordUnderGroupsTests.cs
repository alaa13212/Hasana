using System.Net;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Invites;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Application.TeamSources;
using Hasana.Domain.AuthenticatorCodes;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Whose password signs them in, and keeps a session going, while the provider's groups are the Team source.</summary>
public sealed class PasswordUnderGroupsTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string MEMBER_EMAIL = "mona@alnoor.example";
    private const string NEW_PASSWORD = "a brand new passphrase";

    /// <summary>A sealed secret no key of the test's install opens.</summary>
    private static readonly string OTHER_KEYS_SECRET = "v2:" + Convert.ToBase64String(new byte[60]);

    private static readonly TimeSpan RECHECK = SessionRecheck.INTERVAL;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;


    /// <summary>The browser of Huda, the workspace admin, signed in with her password.</summary>
    private readonly CookieContainer _huda = new();

    /// <summary>The browser of Mona, no workspace admin, signed in with the password of her invite.</summary>
    private readonly CookieContainer _mona = new();

    private HasanaSession _server = null!;
    private int _askedBefore;

    private Outbox Outbox => _server.Outbox;

    /// <summary>How many requests the provider got since the Team source switched.</summary>
    private int AskedCount => _server.Provider.RequestCount - _askedBefore;

    public async ValueTask InitializeAsync()
    {
        _server = HasanaServer.Start(postgres, ServerKind.WebWithEmail);
        await _server.Api<ISetupService>(_huda).SetUpAsync(SetupTests.Form(), Ct);
        await SignInProviderTests.ConnectAsync(_server, _huda);
        await _server.Api<ITeamSourceService>(_huda).MapGroupAsync(new GroupMappingForm { Group = "admins", IsWorkspaceAdmin = true }, Ct);
        await _server.Api<IInviteService>(_mona).AcceptAsync(InviteTests.Accept((await InviteAsync("Mona Al-Saud", MEMBER_EMAIL)).Token), Ct);
        await SetSourceAsync(TeamSource.ProviderGroups);
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_member_is_sent_to_the_provider_whether_or_not_it_fails_and_it_is_not_asked(bool isDown)
    {
        _server.Provider.IsDown = isDown;

        CookieContainer browser = await RefusedSignInAsync(Refusal.ProviderSignInNeeded, new PasswordSignIn { Email = MEMBER_EMAIL, Password = InviteTests.INVITED_PASSWORD });

        SignInState state = await StateAsync(browser);
        Assert.Null(state.Person);
        Assert.True(state is { IsPasswordSignInOn: true, IsPasswordForAdminsOnly: true });
        Assert.Equal(0, AskedCount);
    }

    [Fact]
    public async Task An_admin_is_sent_to_the_provider_while_it_works()
    {
        CookieContainer browser = await RefusedSignInAsync(Refusal.ProviderSignInNeeded, HudaPassword());

        Assert.Null((await StateAsync(browser)).Person);
    }

    [Theory]
    [InlineData(Failure.Down)]
    [InlineData(Failure.TokensDown)]
    [InlineData(Failure.TokensUnreachable)]
    [InlineData(Failure.TokensMoved)]
    [InlineData(Failure.ClientRefused)]
    [InlineData(Failure.ClientUnknown)]
    [InlineData(Failure.ClientRefusedAfterCode)]
    [InlineData(Failure.EntraAppUnknown)]
    [InlineData(Failure.EntraAppDisabled)]
    [InlineData(Failure.ConfigurationDown)]
    [InlineData(Failure.ConfigurationUnreachable)]
    [InlineData(Failure.ConfigurationTimedOut)]
    [InlineData(Failure.ConfigurationNotFound)]
    [InlineData(Failure.ConfigurationMoved)]
    [InlineData(Failure.ConfigurationOfAnotherIssuer)]
    [InlineData(Failure.ConfigurationWithoutHttps)]
    [InlineData(Failure.ConfigurationWithoutTokens)]
    public async Task An_admin_signs_in_with_a_password_while_the_provider_fails(Failure failure)
    {
        Fail(failure);
        CookieContainer browser = new();

        await _server.Api<ISignInService>(browser).SignInAsync(HudaPassword(), Ct);

        Assert.True((await StateAsync(browser)).Person?.IsWorkspaceAdmin);
    }

    [Theory]
    [InlineData(Unclear.ServerError)]
    [InlineData(Unclear.NoJson)]
    [InlineData(Unclear.OtherJson)]
    [InlineData(Unclear.RefusedWithoutReason)]
    [InlineData(Unclear.OwnSignInRefused)]
    [InlineData(Unclear.ConfigurationTooOften)]
    [InlineData(Unclear.ConfigurationServerError)]
    [InlineData(Unclear.ConfigurationNoJson)]
    [InlineData(Unclear.ConfigurationWithoutIssuer)]
    public async Task An_answer_that_does_not_show_a_failure_lets_no_password_in(Unclear answer)
    {
        _server.Provider.AnswerTokens = answer switch
        {
            Unclear.ServerError => _ => new HttpResponseMessage(HttpStatusCode.InternalServerError),
            Unclear.NoJson => _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>") },
            Unclear.OtherJson => _ => new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = JsonContent.Create(new { error = new { code = 7 } }) },
            Unclear.RefusedWithoutReason => _ => new HttpResponseMessage(HttpStatusCode.BadRequest),
            _ => null,
        };
        _server.Provider.AnswerConfiguration = answer switch
        {
            Unclear.ConfigurationTooOften => () => new HttpResponseMessage(HttpStatusCode.TooManyRequests),
            Unclear.ConfigurationServerError => () => new HttpResponseMessage(HttpStatusCode.InternalServerError),
            Unclear.ConfigurationNoJson => () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>") },
            Unclear.ConfigurationWithoutIssuer => () => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { error = "slow down" }) },
            _ => null,
        };
        _server.Provider.IsOwnSignInRefused = answer == Unclear.OwnSignInRefused;

        await RefusedSignInAsync(Refusal.ProviderSignInNeeded, HudaPassword());
    }

    [Theory]
    [InlineData(Meanwhile.PasswordReset)]
    [InlineData(Meanwhile.Deactivated)]
    [InlineData(Meanwhile.AdminNoMore)]
    [InlineData(Meanwhile.PasswordSignInOff)]
    public async Task A_sign_in_stops_at_what_changes_while_the_provider_is_asked(Meanwhile change)
    {
        Fail(Failure.TokensDown);
        HappenOnceWhileAsked(() => ChangeAsync(change));

        CookieContainer browser = await RefusedSignInAsync(Refusal.ProviderSignInNeeded, HudaPassword());

        Assert.Null((await StateAsync(browser)).Person);
    }

    [Fact]
    public async Task A_password_session_ends_when_its_password_is_reset_while_the_provider_is_asked()
    {
        Fail(Failure.TokensDown);
        HappenOnceWhileAsked(() => ChangeAsync(Meanwhile.PasswordReset));
        _server.Clock.Advance(RECHECK);

        Assert.Null((await StateAsync(_huda)).Person);
    }

    [Fact]
    public async Task While_the_client_secret_cannot_be_read_an_admins_password_signs_in_goes_on_and_is_reset()
    {
        await using (HasanaDbContext db = _server.OpenDatabase())
            await db.SignInProviders.ExecuteUpdateAsync(setters => setters.SetProperty(provider => provider.EncryptedClientSecret, OTHER_KEYS_SECRET), Ct);
        CookieContainer browser = new();

        await _server.Api<ISignInService>(browser).SignInAsync(HudaPassword(), Ct);

        Assert.NotNull((await StateAsync(browser)).Person);
        _server.Clock.Advance(RECHECK);
        Assert.NotNull((await StateAsync(browser)).Person);
        Assert.Equal(SavedPassword.ForSessionHere, (await ResetAsync(SetupTests.ADMIN_EMAIL)).Saved);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderSignInFailed, () => HasanaServer.StartProviderSignInAsync(_server.Api<ISignInService>()));
    }

    [Theory]
    [InlineData(SetupTests.ADMIN_EMAIL)]
    [InlineData(MEMBER_EMAIL)]
    [InlineData("nobody@alnoor.example")]
    public async Task A_wrong_password_is_refused_as_ever_and_the_provider_is_not_asked(string email)
    {
        _server.Provider.IsDown = true;

        await RefusedSignInAsync(Refusal.WrongEmailOrPassword, new PasswordSignIn { Email = email, Password = "not the right password" });

        Assert.Equal(0, AskedCount);
    }

    [Fact]
    public async Task An_admin_with_a_code_gives_it_before_the_provider_is_asked()
    {
        string secret = await HudaAddsACodeAsync();
        _server.Provider.IsDown = true;
        await RefusedSignInAsync(Refusal.AuthenticatorCodeRequired, HudaPassword());
        Assert.Equal(0, AskedCount);
        CookieContainer browser = new();

        await _server.Api<ISignInService>(browser).SignInAsync(HudaPassword() with { Code = CodeFor(secret) }, Ct);

        Assert.NotNull((await StateAsync(browser)).Person);
    }

    [Fact]
    public async Task A_code_does_not_let_an_admin_in_while_the_provider_works()
    {
        string secret = await HudaAddsACodeAsync();

        await RefusedSignInAsync(Refusal.ProviderSignInNeeded, HudaPassword() with { Code = CodeFor(secret) });
    }

    [Fact]
    public async Task While_password_sign_in_is_off_no_admin_signs_in_with_one_however_the_provider_fails()
    {
        await _server.SignInThroughProviderAsync(_huda, new ProviderAccount("huda", SetupTests.ADMIN_EMAIL, Groups: ["admins"]));
        SignInProviderSettings settings = await _server.Api<ISignInProviderService>(_huda).SwitchPasswordSignInAsync(new PasswordSignInSwitch { IsOn = false }, Ct);
        Assert.True(settings.IsPasswordForAdminsOnly);
        _server.Provider.IsDown = true;

        await RefusedSignInAsync(Refusal.PasswordSignInOff, HudaPassword());
    }

    [Fact]
    public async Task Open_password_sessions_end_at_the_next_re_check_and_one_from_an_admin_link_goes_on()
    {
        CookieContainer link = new();
        await AdminSignInLinkTests.SignInAsync(_server, link);
        _server.Clock.Advance(RECHECK - TimeSpan.FromSeconds(1));
        Assert.NotNull((await StateAsync(_mona)).Person);
        Assert.NotNull((await StateAsync(_huda)).Person);

        _server.Clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Null((await StateAsync(_mona)).Person);
        Assert.Null((await StateAsync(_huda)).Person);
        Assert.NotNull((await StateAsync(link)).Person);
    }

    [Fact]
    public async Task While_the_provider_fails_only_an_admins_password_session_goes_on_and_ends_once_the_provider_works()
    {
        _server.Provider.IsDown = true;
        _server.Clock.Advance(RECHECK);
        Assert.Null((await StateAsync(_mona)).Person);
        Assert.Equal(0, AskedCount);
        Assert.NotNull((await StateAsync(_huda)).Person);
        _server.Clock.Advance(RECHECK);
        Assert.NotNull((await StateAsync(_huda)).Person);

        _server.Provider.IsDown = false;
        _server.Clock.Advance(RECHECK);

        Assert.Null((await StateAsync(_huda)).Person);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_password_session_ends_when_its_person_is_an_admin_no_more(bool isWhileAsked)
    {
        _server.Provider.AnswerTokens = _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        if (isWhileAsked)
            _server.Provider.WhileConfigurationIsRead = TakeAdminAwayAsync;
        else
            await TakeAdminAwayAsync();
        _server.Clock.Advance(RECHECK);

        Assert.Null((await StateAsync(_huda)).Person);

        Assert.Equal(isWhileAsked, AskedCount > 0);
    }

    [Fact]
    public async Task Password_sessions_go_on_while_teams_are_managed_in_Hasana()
    {
        await SetSourceAsync(TeamSource.Hasana);
        _server.Clock.Advance(RECHECK);

        Assert.NotNull((await StateAsync(_mona)).Person);
        Assert.NotNull((await StateAsync(_huda)).Person);
        Assert.False((await StateAsync(_mona)).IsPasswordForAdminsOnly);
        Assert.Equal(0, AskedCount);
    }

    [Fact]
    public async Task A_members_reset_saves_the_password_and_sends_them_to_the_provider()
    {
        _server.Provider.IsDown = true;

        (SavedPassword saved, CookieContainer browser) = await ResetAsync(MEMBER_EMAIL);

        Assert.Equal(SavedPassword.ForProvider, saved);
        Assert.Null((await StateAsync(browser)).Person);
        await SetSourceAsync(TeamSource.Hasana);
        await _server.Api<ISignInService>(browser).SignInAsync(new PasswordSignIn { Email = MEMBER_EMAIL, Password = NEW_PASSWORD }, Ct);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_admins_reset_starts_a_session_only_while_the_provider_fails(bool isDown)
    {
        _server.Provider.IsDown = isDown;

        (SavedPassword saved, CookieContainer browser) = await ResetAsync(SetupTests.ADMIN_EMAIL);

        Assert.Equal(isDown ? SavedPassword.ForSessionHere : SavedPassword.ForProvider, saved);
        Assert.Equal(isDown, (await StateAsync(browser)).Person is not null);
    }

    [Fact]
    public async Task The_reset_of_an_admin_with_a_code_starts_no_session_while_the_provider_fails()
    {
        await HudaAddsACodeAsync();
        _server.Provider.IsDown = true;

        (SavedPassword saved, CookieContainer browser) = await ResetAsync(SetupTests.ADMIN_EMAIL);

        Assert.Equal(SavedPassword.ForSignInWithCode, saved);
        Assert.Null((await StateAsync(browser)).Person);
    }

    [Fact]
    public async Task A_reset_in_a_browser_signed_in_through_the_provider_keeps_that_session_and_ends_the_others()
    {
        ProviderAccount mona = new("mona-at-provider", MEMBER_EMAIL, Name: "Mona Al-Saud", Groups: ["staff"]);
        CookieContainer elsewhere = new();
        await _server.SignInThroughProviderAsync(_mona, mona);
        await _server.SignInThroughProviderAsync(elsewhere, mona);

        SavedPassword saved = await ResetInAsync(_mona, MEMBER_EMAIL);

        Assert.Equal(SavedPassword.ForSessionHere, saved);
        _server.Clock.Advance(RECHECK);
        Assert.NotNull((await StateAsync(_mona)).Person);
        Assert.Null((await StateAsync(elsewhere)).Person);
    }

    [Fact]
    public async Task A_reset_in_a_browser_signed_in_with_a_password_and_a_code_sends_the_admin_to_the_provider_while_it_works()
    {
        await HudaAddsACodeAsync();

        SavedPassword saved = await ResetInAsync(_huda, SetupTests.ADMIN_EMAIL);

        Assert.Equal(SavedPassword.ForProvider, saved);
        _server.Clock.Advance(RECHECK);
        Assert.Null((await StateAsync(_huda)).Person);
    }

    [Fact]
    public async Task An_accepted_invite_saves_the_password_and_sends_the_person_to_the_provider()
    {
        SentInvite sent = await InviteAsync("Omar Haddad", InviteTests.INVITED_EMAIL);
        CookieContainer browser = new();

        SavedPassword saved = await _server.Api<IInviteService>(browser).AcceptAsync(InviteTests.Accept(sent.Token), Ct);

        Assert.Equal(SavedPassword.ForProvider, saved);
        Assert.Null((await StateAsync(browser)).Person);
        await RefusedSignInAsync(Refusal.ProviderSignInNeeded, new PasswordSignIn { Email = InviteTests.INVITED_EMAIL, Password = InviteTests.INVITED_PASSWORD });
    }

    private static PasswordSignIn HudaPassword() => new() { Email = SetupTests.ADMIN_EMAIL, Password = SetupTests.PASSWORD };

    private string CodeFor(string secret) => new AuthenticatorSecret(secret).CodeAt(AuthenticatorSecret.StepAt(_server.Clock.GetUtcNow()));

    private Task<SignInState> StateAsync(CookieContainer browser) => _server.Api<ISignInService>(browser).GetStateAsync(Ct);

    /// <summary>A fresh browser in which <paramref name="signIn" /> was refused with <paramref name="expected" />.</summary>
    private async Task<CookieContainer> RefusedSignInAsync(Refusal expected, PasswordSignIn signIn)
    {
        CookieContainer browser = new();
        await TestWorkspace.AssertRefusedAsync(expected, () => _server.Api<ISignInService>(browser).SignInAsync(signIn, Ct));
        return browser;
    }

    private Task<SentInvite> InviteAsync(string name, string email) =>
        _server.Api<IInviteService>(_huda).InviteAsync(new InviteForm { Name = name, Email = email }, Ct);

    private async Task SetSourceAsync(TeamSource source)
    {
        await using HasanaDbContext db = _server.OpenDatabase();
        await db.Organisations.ExecuteUpdateAsync(setters => setters.SetProperty(organisation => organisation.TeamSource, source), Ct);
        _askedBefore = _server.Provider.RequestCount;
    }

    private async Task<string> HudaAddsACodeAsync()
    {
        IAuthenticatorCodeService codes = _server.Api<IAuthenticatorCodeService>(_huda);
        string secret = (await codes.StartSetupAsync(Ct)).Secret;
        await codes.AddAsync(new AddAuthenticatorCodeForm { Secret = secret, Password = SetupTests.PASSWORD, Code = CodeFor(secret) }, Ct);
        _server.Clock.Advance(TimeSpan.FromSeconds(31));
        return secret;
    }

    /// <summary>Resets the password of the person with <paramref name="email" /> by a mailed link in a fresh browser.</summary>
    private async Task<(SavedPassword Saved, CookieContainer Browser)> ResetAsync(string email)
    {
        CookieContainer browser = new();
        return (await ResetInAsync(browser, email), browser);
    }

    private async Task<SavedPassword> ResetInAsync(CookieContainer browser, string email)
    {
        await _server.RequestPasswordResetAsync(email);
        return await _server.Api<IPasswordResetService>(browser).ResetAsync(new PasswordResetForm { Token = Outbox.LastTokenTo(email.ToLowerInvariant()), Password = NEW_PASSWORD }, Ct);
    }

    private async Task TakeAdminAwayAsync()
    {
        await using HasanaDbContext db = _server.OpenDatabase();
        await db.People.ExecuteUpdateAsync(setters => setters.SetProperty(person => person.IsWorkspaceAdmin, false), Ct);
    }

    /// <summary>Has <paramref name="happening" /> happen the next time Hasana waits for the provider's configuration, and never after.</summary>
    private void HappenOnceWhileAsked(Func<Task> happening) => _server.Provider.WhileConfigurationIsRead = () =>
    {
        _server.Provider.WhileConfigurationIsRead = null;
        return happening();
    };

    private async Task ChangeAsync(Meanwhile change)
    {
        await using HasanaDbContext db = _server.OpenDatabase();
        await (change switch
        {
            Meanwhile.PasswordReset => ResetAsync(SetupTests.ADMIN_EMAIL),
            Meanwhile.Deactivated => db.People.ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, _server.Clock.GetUtcNow()), Ct),
            Meanwhile.PasswordSignInOff => db.SignInProviders.ExecuteUpdateAsync(setters => setters.SetProperty(provider => provider.IsPasswordSignInOff, true), Ct),
            _ => TakeAdminAwayAsync(),
        });
    }

    private static HttpResponseMessage MovedTo(string address) => new(HttpStatusCode.MovedPermanently) { Headers = { Location = new Uri(address) } };

    private void Fail(Failure failure)
    {
        FakeSignInProvider provider = _server.Provider;
        provider.IsDown = failure == Failure.Down;
        provider.IsClientRefused = failure is Failure.ClientRefused or Failure.ClientRefusedAfterCode;
        provider.IsCodeReadFirst = failure == Failure.ClientRefusedAfterCode;
        provider.TokenEndpoint = failure switch
        {
            Failure.ConfigurationWithoutHttps => "http://login.alnoor.example/token",
            Failure.ConfigurationWithoutTokens => null,
            _ => provider.TokenEndpoint,
        };

        provider.AnswerConfiguration = failure switch
        {
            Failure.ConfigurationDown => () => new HttpResponseMessage(HttpStatusCode.BadGateway),
            Failure.ConfigurationUnreachable => () => throw new HttpRequestException("Connection refused."),
            Failure.ConfigurationTimedOut => () => throw new TaskCanceledException("Too slow."),
            Failure.ConfigurationNotFound => () => new HttpResponseMessage(HttpStatusCode.NotFound),
            Failure.ConfigurationMoved => () => MovedTo("https://login.elsewhere.example/.well-known/openid-configuration"),
            Failure.ConfigurationOfAnotherIssuer => () => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { issuer = "https://login.elsewhere.example" }) },
            _ => null,
        };
        provider.AnswerTokens = failure switch
        {
            Failure.TokensDown => _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            Failure.TokensUnreachable => _ => throw new HttpRequestException("Connection refused."),
            Failure.TokensMoved => _ => MovedTo("https://login.elsewhere.example/token"),
            Failure.ClientUnknown => _ => FakeSignInProvider.Refusal(HttpStatusCode.BadRequest, "unauthorized_client"),
            Failure.EntraAppUnknown => grant => grant == "client_credentials" ? FakeSignInProvider.EntraRefusal(700016) : null,
            Failure.EntraAppDisabled => grant => grant == "client_credentials" ? FakeSignInProvider.EntraRefusal(7000112) : null,
            _ => null,
        };
    }

    /// <summary>How the provider fails.</summary>
    public enum Failure
    {
        Down,
        TokensDown,
        TokensUnreachable,
        TokensMoved,
        ClientRefused,
        ClientUnknown,
        ClientRefusedAfterCode,
        EntraAppUnknown,
        EntraAppDisabled,
        ConfigurationDown,
        ConfigurationUnreachable,
        ConfigurationTimedOut,
        ConfigurationNotFound,
        ConfigurationMoved,
        ConfigurationOfAnotherIssuer,
        ConfigurationWithoutHttps,
        ConfigurationWithoutTokens,
    }

    /// <summary>What happens to an admin's right to sign in with a password while Hasana waits for the provider.</summary>
    public enum Meanwhile
    {
        PasswordReset,
        Deactivated,
        AdminNoMore,
        PasswordSignInOff,
    }

    /// <summary>An answer of the provider that says neither that it is out of reach nor that it refuses Hasana's client.</summary>
    public enum Unclear
    {
        ServerError,
        NoJson,
        OtherJson,
        RefusedWithoutReason,
        OwnSignInRefused,
        ConfigurationTooOften,
        ConfigurationServerError,
        ConfigurationNoJson,
        ConfigurationWithoutIssuer,
    }
}
