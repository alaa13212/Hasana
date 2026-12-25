using System.Net;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Invites;
using Hasana.Application.Push;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.AuthenticatorCodes;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hasana.Server.Apis.Tests;

/// <summary>The sessions and Push devices a completed password reset ends, and those that go on.</summary>
public sealed class PasswordResetEndsAccessTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan RECHECK = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan SECOND = TimeSpan.FromSeconds(1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakePushDevice _phone = new();
    private readonly FakePushDevice _laptop = new();
    private readonly FakePushDevice _tablet = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;

    /// <summary>The workspace admin whose password is reset.</summary>
    private TestWorkspace.Member _huda = null!;

    private HasanaSession Server => _workspace.Server;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, IsolatedServer.WebOnHttps);
        _huda = await _workspace.AddAdminAsync("Huda Karim");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (await _workspace.CreateTeamAsync("Art"), TeamRole.Member));
    }

    public async ValueTask DisposeAsync()
    {
        _phone.Dispose();
        _laptop.Dispose();
        _tablet.Dispose();
        await _workspace.DisposeAsync();
    }

    [Fact]
    public async Task Every_other_session_ends_at_its_next_re_check_however_it_signed_in_and_the_one_of_the_reset_goes_on()
    {
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);
        CookieContainer[] others = [Server.CreateSessionBrowser(_huda.Id), await SignInAsync(), await SignInWithLinkAsync(), await SignInThroughProviderAsync()];
        CookieContainer here = new();

        await _workspace.ResetPasswordAsync(_huda, here);

        Server.Clock.Advance(RECHECK - SECOND);
        Assert.All(await AreLiveAsync(others), Assert.True);
        Server.Clock.Advance(SECOND);
        Assert.All(await AreLiveAsync(others), Assert.False);
        Assert.All(await AreLiveAsync(here, _mona.Browser), Assert.True);
    }

    [Fact]
    public async Task Sessions_started_after_a_reset_go_on_until_the_next_one()
    {
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);
        CookieContainer here = new();
        await _workspace.ResetPasswordAsync(_huda, here);
        CookieContainer[] later = [here, await SignInAsync(), await SignInWithLinkAsync(), await SignInThroughProviderAsync()];

        Server.Clock.Advance(RECHECK);
        Assert.All(await AreLiveAsync(later), Assert.True);
        await _workspace.ResetPasswordAsync(_huda, new CookieContainer());
        Server.Clock.Advance(RECHECK);

        Assert.All(await AreLiveAsync(later), Assert.False);
    }

    [Fact]
    public async Task Push_ends_at_once_in_every_browser_but_the_one_of_the_reset()
    {
        CookieContainer laptop = Server.CreateSessionBrowser(_huda.Id);
        await PushOn(_huda.Browser).TurnOnAsync(_phone.Form, Ct);
        await PushOn(laptop).TurnOnAsync(_laptop.Form, Ct);
        await PushOn(_mona.Browser).TurnOnAsync(_tablet.Form, Ct);

        await _workspace.ResetPasswordAsync(_huda, _huda.Browser);

        Assert.True(Assert.Single((await PushOn(_huda.Browser).GetAsync(Ct)).Devices).IsHere);
        Assert.Single((await PushOn(_mona.Browser).GetAsync(Ct)).Devices);
    }

    [Fact]
    public async Task A_session_from_before_the_reset_turns_no_push_on_while_it_waits_for_its_re_check()
    {
        CookieContainer here = new();
        await _workspace.ResetPasswordAsync(_huda, here);

        await TestWorkspace.AssertRefusedAsync(Refusal.SessionEndedByPasswordReset, () => PushOn(_huda.Browser).TurnOnAsync(_phone.Form, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.SessionEndedByPasswordReset, () => PushOn(_huda.Browser).RenewAsync(_phone.Form, Ct));

        await PushOn(here).TurnOnAsync(_phone.Form, Ct);
        Assert.Single((await PushOn(here).GetAsync(Ct)).Devices);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Turning_push_on_in_an_old_session_during_a_reset_leaves_no_device(bool isResetFirst)
    {
        await PushOn(_huda.Browser).GetAsync(Ct);
        await using HasanaDbContext db = _workspace.OpenDatabase();

        Func<Task> turnOn = () => PushOn(_huda.Browser).TurnOnAsync(_phone.Form, Ct);
        Func<Task> reset = await _workspace.PrepareResetAsync(_huda);
        (Refusal? first, Refusal? second) = await Server.InTurnAsync($"SELECT 1 FROM people WHERE id = {_huda.Id} FOR NO KEY UPDATE", isResetFirst ? (reset, turnOn) : (turnOn, reset));

        Assert.Null(first);
        Assert.Equal(isResetFirst ? Refusal.SessionEndedByPasswordReset : null, second);
        Assert.False(await db.PushDevices.AnyAsync(device => device.PersonId == _huda.Id, Ct));
    }

    [Fact]
    public async Task With_an_authenticator_code_a_reset_starts_no_session_and_revives_none_an_earlier_reset_ended()
    {
        CookieContainer old = await SignInAsync();
        await GiveAuthenticatorCodeAsync();
        CookieContainer signedOut = new();

        await _workspace.ResetPasswordAsync(_huda, signedOut);
        Assert.False(await IsLiveAsync(signedOut));
        await _workspace.ResetPasswordAsync(_huda, old);
        Server.Clock.Advance(RECHECK);
        Assert.False(await IsLiveAsync(old));
    }

    [Fact]
    public async Task With_an_authenticator_code_the_browser_that_resets_stays_signed_in()
    {
        await GiveAuthenticatorCodeAsync();

        await _workspace.ResetPasswordAsync(_huda, _huda.Browser);

        Server.Clock.Advance(RECHECK);
        Assert.True(await IsLiveAsync(_huda.Browser));
    }

    [Fact]
    public async Task A_session_from_before_the_reset_adds_no_authenticator_code_however_it_signed_in()
    {
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);
        CookieContainer[] old = [await SignInAsync(), await SignInWithLinkAsync(), await SignInThroughProviderAsync()];
        await _workspace.ResetPasswordAsync(_huda, new CookieContainer());

        foreach (CookieContainer browser in old)
            await TestWorkspace.AssertRefusedAsync(Refusal.SessionEndedByPasswordReset, () => AddAuthenticatorCodeAsync(browser));

        await SignInAsync();
    }

    [Fact]
    public async Task An_authenticator_code_that_waits_for_a_reset_is_not_added()
    {
        CookieContainer old = await SignInWithLinkAsync();
        RivalChange reset = new($"SELECT 1 FROM people WHERE id = {_huda.Id} FOR UPDATE",
            db => db.People.Where(person => person.Id == _huda.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.SessionVersion, 1), Ct));
        Refusal? outcome = null;

        await reset.GoFirstAsync(Server, async () => outcome = await TestWorkspace.OutcomeAsync(() => AddAuthenticatorCodeAsync(old)));

        Assert.Equal(Refusal.SessionEndedByPasswordReset, outcome);
        await SignInAsync();
    }

    [Fact]
    public async Task Signing_in_with_an_old_hash_during_a_reset_does_not_bring_the_old_password_back()
    {
        PasswordHasher<Person> outdated = new(Options.Create(new PasswordHasherOptions { CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV2 }));
        await using HasanaDbContext read = _workspace.OpenDatabase();
        string old = outdated.HashPassword(new Person(), SetupTests.PASSWORD);
        await SetHashAsync(read, old);
        RivalChange reset = new($"SELECT 1 FROM people WHERE id = {_huda.Id} FOR UPDATE", db => SetHashAsync(db, "the hash of the reset"));

        await reset.GoFirstAsync(Server, SignInAsync);

        Assert.Equal("the hash of the reset", await ReadHashAsync(read));
        await SetHashAsync(read, old);
        await SignInAsync();
        Assert.NotEqual(old, await ReadHashAsync(read));
    }

    [Fact]
    public async Task Accepting_an_invite_ends_nothing()
    {
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);
        CookieContainer sara = new();
        SignedInPerson? invitee = await Server.SignInThroughProviderAsync(sara, new ProviderAccount("sara-at-provider", "sara@alnoor.example", Name: "Sara Al-Qahtani"));
        SentInvite sent = await Server.Api<IInviteService>(_workspace.Admin.Browser).InviteAsync(new InviteForm { Name = "Sara Al-Qahtani", Email = "sara@alnoor.example", ConfirmedPersonId = invitee?.Id }, Ct);
        CookieContainer invited = new();

        await Server.Api<IInviteService>(invited).AcceptAsync(InviteTests.Accept(sent.Token), Ct);

        Server.Clock.Advance(RECHECK);
        Assert.All(await AreLiveAsync(sara, invited), Assert.True);
    }

    private Task SetHashAsync(HasanaDbContext db, string hash) =>
        db.People.Where(person => person.Id == _huda.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.PasswordHash, hash), Ct);

    private Task<string?> ReadHashAsync(HasanaDbContext db) => db.People.Where(person => person.Id == _huda.Id).Select(person => person.PasswordHash).SingleAsync(Ct);

    /// <summary>The session of <paramref name="browser" /> adds an authenticator code whose app shows the right code, with the current password.</summary>
    private async Task AddAuthenticatorCodeAsync(CookieContainer browser)
    {
        IAuthenticatorCodeService codes = Server.Api<IAuthenticatorCodeService>(browser);
        string secret = (await codes.StartSetupAsync(Ct)).Secret;
        string code = new AuthenticatorSecret(secret).CodeAt(AuthenticatorSecret.StepAt(Server.Clock.GetUtcNow()));
        await codes.AddAsync(new AddAuthenticatorCodeForm { Secret = secret, Password = SetupTests.PASSWORD, Code = code }, Ct);
    }

    private IPushDeviceService PushOn(CookieContainer browser) => Server.Api<IPushDeviceService>(browser);

    private async Task GiveAuthenticatorCodeAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.People.Where(person => person.Id == _huda.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.EncryptedAuthenticatorSecret, "v1:AAAA"), Ct);
    }

    private async Task<CookieContainer> SignInAsync()
    {
        CookieContainer browser = new();
        await Server.Api<ISignInService>(browser).SignInAsync(new PasswordSignIn { Email = _huda.Email, Password = SetupTests.PASSWORD }, Ct);
        return browser;
    }

    /// <summary>A browser signed in with an admin sign-in link printed for Huda.</summary>
    private async Task<CookieContainer> SignInWithLinkAsync()
    {
        SecretToken token = SecretToken.Create();
        await using HasanaDbContext db = _workspace.OpenDatabase();
        db.AdminSignInLinks.Add(new AdminSignInLink { PersonId = _huda.Id, TokenHash = TokenHashes.Of(token.Value), ExpiresAt = Server.Clock.GetUtcNow() + RECHECK });
        await db.SaveChangesAsync(Ct);
        CookieContainer browser = new();
        await Server.Api<ISignInService>(browser).SignInWithAdminSignInLinkAsync(new OpenedAdminSignInLink { Token = token.Value }, Ct);
        return browser;
    }

    private async Task<CookieContainer> SignInThroughProviderAsync()
    {
        CookieContainer browser = new();
        Assert.Equal(_huda.Id, (await Server.SignInThroughProviderAsync(browser, new ProviderAccount("huda-at-provider", _huda.Email)))?.Id);
        return browser;
    }

    private async Task<bool> IsLiveAsync(CookieContainer browser) => (await Server.Api<ISignInService>(browser).GetStateAsync(Ct)).Person is not null;

    private async Task<bool[]> AreLiveAsync(params CookieContainer[] browsers) => await Task.WhenAll(browsers.Select(IsLiveAsync));
}
