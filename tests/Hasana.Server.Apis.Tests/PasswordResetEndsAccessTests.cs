using System.Net;
using Hasana.Application.Invites;
using Hasana.Application.Push;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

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
    private AccountBrowsers _browsers = null!;
    private TestWorkspace.Member _mona = null!;

    /// <summary>The workspace admin whose password is reset.</summary>
    private TestWorkspace.Member _huda = null!;

    private HasanaSession Server => _workspace.Server;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebOnHttps);
        _huda = await _workspace.AddAdminAsync("Huda Karim");
        _browsers = new AccountBrowsers(_workspace, _huda);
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
        CookieContainer[] others = [Server.CreateSessionBrowser(_huda.Id), await _browsers.SignInAsync(), await _browsers.SignInWithLinkAsync(), await _browsers.SignInThroughProviderAsync()];
        CookieContainer here = new();

        await _workspace.ResetPasswordAsync(_huda, here);

        Server.Clock.Advance(RECHECK - SECOND);
        Assert.All(await _browsers.AreLiveAsync(others), Assert.True);
        Server.Clock.Advance(SECOND);
        Assert.All(await _browsers.AreLiveAsync(others), Assert.False);
        Assert.All(await _browsers.AreLiveAsync(here, _mona.Browser), Assert.True);
    }

    [Fact]
    public async Task Sessions_started_after_a_reset_go_on_until_the_next_one()
    {
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);
        CookieContainer here = new();
        await _workspace.ResetPasswordAsync(_huda, here);
        CookieContainer[] later = [here, await _browsers.SignInAsync(), await _browsers.SignInWithLinkAsync(), await _browsers.SignInThroughProviderAsync()];

        Server.Clock.Advance(RECHECK);
        Assert.All(await _browsers.AreLiveAsync(later), Assert.True);
        await _workspace.ResetPasswordAsync(_huda, new CookieContainer());
        Server.Clock.Advance(RECHECK);

        Assert.All(await _browsers.AreLiveAsync(later), Assert.False);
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

        await TestWorkspace.AssertRefusedAsync(Refusal.SessionEndedBySecurityChange, () => PushOn(_huda.Browser).TurnOnAsync(_phone.Form, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.SessionEndedBySecurityChange, () => PushOn(_huda.Browser).RenewAsync(_phone.Form, Ct));

        await PushOn(here).TurnOnAsync(_phone.Form, Ct);
        Assert.Single((await PushOn(here).GetAsync(Ct)).Devices);
    }

    [Fact]
    public async Task With_an_authenticator_code_a_reset_starts_no_session_and_revives_none_an_earlier_reset_ended()
    {
        CookieContainer old = await _browsers.SignInAsync();
        await GiveAuthenticatorCodeAsync();
        CookieContainer signedOut = new();

        await _workspace.ResetPasswordAsync(_huda, signedOut);
        Assert.False(await _browsers.IsLiveAsync(signedOut));
        await _workspace.ResetPasswordAsync(_huda, old);
        Server.Clock.Advance(RECHECK);
        Assert.False(await _browsers.IsLiveAsync(old));
    }

    [Fact]
    public async Task With_an_authenticator_code_the_browser_that_resets_stays_signed_in()
    {
        await GiveAuthenticatorCodeAsync();

        await _workspace.ResetPasswordAsync(_huda, _huda.Browser);

        Server.Clock.Advance(RECHECK);
        Assert.True(await _browsers.IsLiveAsync(_huda.Browser));
    }

    [Fact]
    public async Task With_an_authenticator_code_a_reset_does_not_put_off_the_next_re_check_of_its_session()
    {
        CookieContainer here = await _browsers.SignInWithLinkAsync();
        await GiveAuthenticatorCodeAsync();
        Server.Clock.Advance(RECHECK - SECOND);

        await _workspace.ResetPasswordAsync(_huda, here);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.People.Where(person => person.Id == _huda.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.SessionVersion, person => person.SessionVersion + 1), Ct);
        Assert.True(await _browsers.IsLiveAsync(here));
        Server.Clock.Advance(SECOND);
        Assert.False(await _browsers.IsLiveAsync(here));
    }

    [Fact]
    public async Task A_session_from_before_the_reset_adds_no_authenticator_code_however_it_signed_in()
    {
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);
        CookieContainer[] old = [await _browsers.SignInAsync(), await _browsers.SignInWithLinkAsync(), await _browsers.SignInThroughProviderAsync()];
        await _workspace.ResetPasswordAsync(_huda, new CookieContainer());

        foreach (CookieContainer browser in old)
            await TestWorkspace.AssertRefusedAsync(Refusal.SessionEndedBySecurityChange, () => _browsers.AddCodeAsync(browser));

        await _browsers.SignInAsync();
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
        Assert.All(await _browsers.AreLiveAsync(sara, invited), Assert.True);
    }

    private IPushDeviceService PushOn(CookieContainer browser) => Server.Api<IPushDeviceService>(browser);

    private async Task GiveAuthenticatorCodeAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.People.Where(person => person.Id == _huda.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.EncryptedAuthenticatorSecret, "v2:AAAA"), Ct);
    }
}
