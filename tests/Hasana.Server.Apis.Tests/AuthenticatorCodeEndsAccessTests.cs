using System.Net;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.People;
using Hasana.Application.Push;
using Hasana.Application.Refusals;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The sessions and Push devices of a person that adding or removing their authenticator code ends, and those that go on.</summary>
public sealed class AuthenticatorCodeEndsAccessTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan RECHECK = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan SECOND = TimeSpan.FromSeconds(1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private AccountBrowsers _browsers = null!;

    /// <summary>The workspace admin whose authenticator code is added and removed.</summary>
    private TestWorkspace.Member _huda = null!;

    private HasanaSession Server => _workspace.Server;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebOnHttps);
        _huda = await _workspace.AddAdminAsync("Huda Karim");
        _browsers = new AccountBrowsers(_workspace, _huda);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Every_other_session_ends_at_its_next_re_check_however_it_signed_in_and_the_one_of_the_change_goes_on(bool isAdding)
    {
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);
        Func<CookieContainer, Task> change = await PrepareAsync(isAdding);
        CookieContainer[] others = [Server.CreateSessionBrowser(_workspace.Admin.Id), await _browsers.SignInAsync(), await _browsers.SignInWithLinkAsync(), await _browsers.SignInThroughProviderAsync()];

        await change(_huda.Browser);

        Assert.All(await _browsers.AreLiveAsync(others), Assert.True);
        Server.Clock.Advance(RECHECK);
        bool[] areLive = await _browsers.AreLiveAsync(others);
        Assert.Equal([true, false, false, false], areLive);
        Assert.True(await _browsers.IsLiveAsync(_huda.Browser));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_provider_session_that_makes_the_change_keeps_its_refresh_token_for_its_re_checks(bool isAdding)
    {
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);
        Func<CookieContainer, Task> change = await PrepareAsync(isAdding);
        CookieContainer here = await _browsers.SignInThroughProviderAsync();

        await change(here);

        Server.Clock.Advance(RECHECK);
        Assert.True(await _browsers.IsLiveAsync(here));
        Assert.Equal(1, Server.Provider.RefreshCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_session_that_makes_the_change_still_ends_24_hours_after_its_groups_were_read(bool isAdding)
    {
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);
        Func<CookieContainer, Task> change = await PrepareAsync(isAdding);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Organisations.ExecuteUpdateAsync(setters => setters.SetProperty(organisation => organisation.TeamSource, TeamSource.ProviderGroups), Ct);
        Server.Provider.HasRefreshTokens = false;
        CookieContainer here = await _browsers.SignInThroughProviderAsync("artists");
        Server.Clock.Advance(TimeSpan.FromHours(10));

        await change(here);

        Server.Clock.Advance(TimeSpan.FromHours(14) - SECOND);
        Assert.True(await _browsers.IsLiveAsync(here));
        Server.Clock.Advance(SECOND);
        Assert.False(await _browsers.IsLiveAsync(here));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_change_does_not_put_off_the_next_re_check_of_its_session(bool isAdding)
    {
        Func<CookieContainer, Task> change = await PrepareAsync(isAdding);
        CookieContainer here = await _browsers.SignInWithLinkAsync();
        await Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_huda.Id, Ct);
        Server.Clock.Advance(RECHECK - SECOND);

        await change(here);

        Assert.True(await _browsers.IsLiveAsync(here));
        Server.Clock.Advance(SECOND);
        Assert.False(await _browsers.IsLiveAsync(here));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Push_ends_at_once_in_every_browser_but_the_one_of_the_change(bool isAdding)
    {
        Func<CookieContainer, Task> change = await PrepareAsync(isAdding);
        using FakePushDevice phone = new();
        using FakePushDevice laptop = new();
        await PushOn(_huda.Browser).TurnOnAsync(phone.Form, Ct);
        await PushOn(await _browsers.SignInWithLinkAsync()).TurnOnAsync(laptop.Form, Ct);

        await change(_huda.Browser);

        Assert.True(Assert.Single((await PushOn(_huda.Browser).GetAsync(Ct)).Devices).IsHere);
    }

    [Fact]
    public async Task A_person_held_back_until_they_add_a_code_goes_on_in_the_browser_they_added_it_in()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Organisations.ExecuteUpdateAsync(setters => setters.SetProperty(organisation => organisation.IsAuthenticatorCodeRequired, true), Ct);
        IAuthenticatorCodeService codes = Server.Api<IAuthenticatorCodeService>(_huda.Browser);
        Assert.True((await codes.GetStatusAsync(Ct)).ShouldAddCode);

        await _browsers.AddCodeAsync(_huda.Browser);

        Assert.False((await codes.GetStatusAsync(Ct)).ShouldAddCode);
        Server.Clock.Advance(RECHECK);
        Assert.NotEmpty(await Server.Api<IPersonService>(_huda.Browser).ListAsync(Ct));
    }

    [Fact]
    public async Task A_session_from_before_a_change_removes_no_code_and_uses_none_up_while_it_waits_for_its_re_check()
    {
        CookieContainer old = await _browsers.SignInWithLinkAsync();
        await _browsers.AddCodeAndWaitAsync(_huda.Browser);

        await TestWorkspace.AssertRefusedAsync(Refusal.SessionEndedBySecurityChange, () => _browsers.RemoveCodeAsync(old));

        await _browsers.RemoveCodeAsync(_huda.Browser);
        Server.Clock.Advance(RECHECK);
        Assert.False(await _browsers.IsLiveAsync(old));
    }

    private IPushDeviceService PushOn(CookieContainer browser) => Server.Api<IPushDeviceService>(browser);

    /// <summary>The change a browser makes: adding an authenticator code, or removing the one Huda is given here first.</summary>
    private async Task<Func<CookieContainer, Task>> PrepareAsync(bool isAdding)
    {
        if (isAdding)
            return _browsers.AddCodeAsync;

        await _browsers.AddCodeAndWaitAsync(_huda.Browser);
        return browser => _browsers.RemoveCodeAsync(browser);
    }
}
