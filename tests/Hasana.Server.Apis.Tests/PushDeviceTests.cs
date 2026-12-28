using System.Net;
using Hasana.Application.People;
using Hasana.Application.Push;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Domain.Push;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Agents;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Push;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

public sealed class PushDeviceTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const int RACES = 5;
    private const string ANDROID_CHROME = "Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Mobile Safari/537.36";
    private const string MAC_SAFARI = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/26.0 Safari/605.1.15";
    private const string IPHONE_APP = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148";
    private const string WINDOWS_EDGE = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36 Edg/140.0.0.0";
    private const string LINUX_FIREFOX = "Mozilla/5.0 (X11; Linux x86_64; rv:140.0) Gecko/20100101 Firefox/140.0";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakePushDevice _phone = new();
    private readonly FakePushDevice _laptop = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private CookieContainer _hudaLaptop = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebOnHttps);
        (Person mona, Person huda) = await _workspace.SeedAsync(seed =>
        {
            Team artTeam = seed.Team("Art");
            return (
                seed.Person("Mona Al-Saud", (artTeam, TeamRole.Member)),
                seed.Person("Huda Karim", (artTeam, TeamRole.Member)));
        });
        _mona = _workspace.MemberFor(mona);
        _huda = _workspace.MemberFor(huda);
        _hudaLaptop = _workspace.Server.CreateSessionBrowser(_huda.Id);
    }

    public async ValueTask DisposeAsync()
    {
        _phone.Dispose();
        _laptop.Dispose();
        await _workspace.DisposeAsync();
    }

    [Theory]
    [InlineData(ANDROID_CHROME, true, PushBrowser.Chrome, PushSystem.Android)]
    [InlineData(MAC_SAFARI, false, PushBrowser.Safari, PushSystem.MacOs)]
    [InlineData(MAC_SAFARI, true, PushBrowser.Safari, PushSystem.IPad)]
    [InlineData(IPHONE_APP, true, PushBrowser.Safari, PushSystem.IPhone)]
    [InlineData(WINDOWS_EDGE, false, PushBrowser.Edge, PushSystem.Windows)]
    [InlineData(LINUX_FIREFOX, false, PushBrowser.Firefox, PushSystem.Linux)]
    [InlineData("curl/8", false, PushBrowser.Other, PushSystem.Other)]
    public async Task A_device_is_listed_with_its_browser_system_and_last_use(string userAgent, bool hasTouch, PushBrowser browser, PushSystem system)
    {
        IPushDeviceService push = _workspace.Server.Api<IPushDeviceService>(_huda.Browser, new UserAgentHandler(userAgent));
        PushDeviceForm form = _phone.Form;
        form.HasTouch = hasTouch;
        await push.TurnOnAsync(form, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        await push.RenewAsync(form, Ct);

        PushSetup setup = await push.GetAsync(Ct);

        PushDeviceView device = Assert.Single(setup.Devices);
        Assert.True(setup.IsOnHere);
        Assert.Equal((browser, system, _workspace.Server.Clock.GetUtcNow(), true), (device.Browser, device.System, device.LastUsedAt, device.IsHere));
    }

    [Fact]
    public async Task A_person_removes_their_own_devices_and_nobody_else_sees_or_removes_them_admins_included()
    {
        await PushOn(_huda.Browser).TurnOnAsync(_phone.Form, Ct);
        await PushOn(_hudaLaptop).TurnOnAsync(_laptop.Form, Ct);
        IReadOnlyList<PushDeviceView> devices = (await PushOn(_huda.Browser).GetAsync(Ct)).Devices;
        long laptop = devices.Single(device => !device.IsHere).Id;

        foreach (TestWorkspace.Member other in new[] { _workspace.Admin, _mona })
        {
            Assert.Empty((await PushOn(other.Browser).GetAsync(Ct)).Devices);
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPushDevice, () => PushOn(other.Browser).RemoveAsync(laptop, Ct));
        }

        await PushOn(_huda.Browser).RemoveAsync(laptop, Ct);

        Assert.True(Assert.Single((await PushOn(_huda.Browser).GetAsync(Ct)).Devices).IsHere);
        Assert.False((await PushOn(_hudaLaptop).GetAsync(Ct)).IsOnHere);
        Assert.False(await PushOn(_hudaLaptop).RenewAsync(_laptop.Form, Ct));
    }

    [Fact]
    public async Task Signing_out_ends_push_on_that_browser_only()
    {
        await PushOn(_huda.Browser).TurnOnAsync(_phone.Form, Ct);
        await PushOn(_hudaLaptop).TurnOnAsync(_laptop.Form, Ct);

        await _workspace.Server.Api<ISignInService>(_hudaLaptop).SignOutAsync(Ct);

        Assert.True(Assert.Single((await PushOn(_huda.Browser).GetAsync(Ct)).Devices).IsHere);
    }

    [Fact]
    public async Task A_session_that_ran_out_leaves_push_on_until_someone_else_signs_in_there()
    {
        await PushOn(_huda.Browser).TurnOnAsync(_phone.Form, Ct);
        await PushOn(_hudaLaptop).TurnOnAsync(_laptop.Form, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(31));
        Assert.Null((await _workspace.Server.Api<ISignInService>(_hudaLaptop).GetStateAsync(Ct)).Person);

        await SignInAsync(_hudaLaptop, _huda);
        Assert.Equal((true, 2), await StandingAsync(_hudaLaptop));
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(31));
        await SignInAsync(_hudaLaptop, _mona);
        Assert.Equal((false, 0), await StandingAsync(_hudaLaptop));
        await SignInAsync(_huda.Browser, _huda);

        Assert.Equal((true, 1), await StandingAsync(_huda.Browser));
    }

    [Fact]
    public async Task A_browser_whose_cookies_were_cleared_is_known_by_its_address()
    {
        await PushOn(_huda.Browser).TurnOnAsync(_phone.Form, Ct);
        CookieContainer cleared = _workspace.Server.CreateSessionBrowser(_huda.Id);
        CookieContainer monas = _workspace.Server.CreateSessionBrowser(_mona.Id);

        Assert.True(await PushOn(cleared).RenewAsync(_phone.Form, Ct));
        Assert.Equal((true, 1), await StandingAsync(cleared));
        Assert.False(await PushOn(monas).RenewAsync(_phone.Form, Ct));

        Assert.Equal((false, 0), await StandingAsync(cleared));
    }

    [Theory]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/a", true)]
    [InlineData("https://web.push.apple.com/a", true)]
    [InlineData("https://db5p.notify.windows.com/w/?token=a", true)]
    [InlineData("https://fcm.googleapis.com:443/fcm/send/a", true)]
    [InlineData("https://fcm.googleapis.com:8443/fcm/send/a", false)]
    [InlineData("http://fcm.googleapis.com/fcm/send/a", false)]
    [InlineData("https://fcm.googleapis.com.evil.example/a", false)]
    [InlineData("https://evilpush.apple.com.example/a", false)]
    [InlineData("https://notpush.apple.com/a", false)]
    [InlineData("https://push.alnoor.example/a", false)]
    [InlineData("https://127.0.0.1/a", false)]
    [InlineData("not an address", false)]
    public async Task Push_goes_only_to_https_addresses_of_known_push_services(string address, bool isKnown)
    {
        _phone.Address = address;

        Assert.Equal(isKnown ? null : Refusal.UnknownPushService, await TestWorkspace.OutcomeAsync(() => PushOn(_huda.Browser).TurnOnAsync(_phone.Form, Ct)));
    }

    [Fact]
    public async Task Keys_no_message_can_be_encrypted_for_are_refused()
    {
        PushDeviceForm offCurve = _phone.Form;
        offCurve.PublicKey = "B" + new string('A', 86);
        PushDeviceForm shortSecret = _phone.Form;
        shortSecret.Secret = "AAAA";

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPushKeys, () => PushOn(_huda.Browser).TurnOnAsync(offCurve, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPushKeys, () => PushOn(_huda.Browser).TurnOnAsync(shortSecret, Ct));
    }

    [Fact]
    public async Task The_install_adds_push_services_of_its_own()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres, builder =>
        {
            HasanaServer.WebOnHttps(builder);
            builder.UseSetting(PushHosts.HOSTS_KEY, "push.alnoor.example, *.push.example.com");
        });
        IPushDeviceService push = workspace.Server.Api<IPushDeviceService>(workspace.Admin.Browser);
        foreach (string address in new[] { "https://push.alnoor.example/a", "https://eu.push.example.com/a", "https://fcm.googleapis.com/a" })
        {
            _phone.Address = address;
            await push.TurnOnAsync(_phone.Form, Ct);
        }

        Assert.Single((await push.GetAsync(Ct)).Devices);
    }

    [Theory]
    [InlineData(OrganisationSecrets.KEY_SETTING, "")]
    [InlineData(ConfiguredAddress.PUBLIC_URL_KEY, "http://localhost:8080")]
    public async Task An_install_without_a_secret_key_or_an_https_address_cannot_turn_push_on(string setting, string value)
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres, builder =>
        {
            HasanaServer.WebOnHttps(builder);
            builder.UseSetting(setting, value);
        });
        IPushDeviceService push = workspace.Server.Api<IPushDeviceService>(workspace.Admin.Browser);

        Assert.Null((await push.GetAsync(Ct)).PublicKey);
        await TestWorkspace.AssertRefusedAsync(Refusal.PushNotSetUp, () => push.TurnOnAsync(_phone.Form, Ct));
    }

    [Fact]
    public async Task Hasana_makes_one_key_pair_keeps_it_encrypted_and_replaces_it_when_it_cannot_be_read()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebOnHttps);
        IPushDeviceService push = workspace.Server.Api<IPushDeviceService>(workspace.Admin.Browser);
        string?[] keys = (await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => push.GetAsync(Ct)))).Select(setup => setup.PublicKey).Distinct().ToArray();
        await using HasanaDbContext db = workspace.OpenDatabase();
        PushKeyPair pair = await db.PushKeyPairs.SingleAsync(Ct);

        Assert.Equal([pair.PublicKey], keys);
        Assert.StartsWith("v2:", pair.EncryptedPrivateKey, StringComparison.Ordinal);
        pair.EncryptedPrivateKey = "v2:AAAA";
        await db.SaveChangesAsync(Ct);
        string? replaced = (await push.GetAsync(Ct)).PublicKey;
        Assert.NotNull(replaced);
        Assert.NotEqual(pair.PublicKey, replaced);
        Assert.Equal(replaced, (await push.GetAsync(Ct)).PublicKey);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Turning_push_on_as_the_person_is_deactivated_leaves_no_device(bool isDeactivatedFirst)
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebOnHttps);
        TestWorkspace.Member nora = await workspace.AddPersonToAsync("Nora Aziz", (await workspace.CreateTeamAsync("Ink"), TeamRole.Member));
        IPushDeviceService push = workspace.Server.Api<IPushDeviceService>(nora.Browser);
        await push.GetAsync(Ct);
        await using HasanaDbContext db = workspace.OpenDatabase();
        await using IDbContextTransaction stall = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE id = {nora.Id} FOR NO KEY UPDATE", Ct);

        IPersonService people = workspace.Server.Api<IPersonService>(workspace.Admin.Browser);
        Func<Task> turnOn = () => push.TurnOnAsync(_phone.Form, Ct);
        Func<Task> deactivate = () => people.DeactivateAsync(nora.Id, Ct);
        Task<Refusal?> first = TestWorkspace.OutcomeAsync(isDeactivatedFirst ? deactivate : turnOn);
        await workspace.WaitForBlockedAsync(1);
        Task<Refusal?> second = TestWorkspace.OutcomeAsync(isDeactivatedFirst ? turnOn : deactivate);
        await workspace.WaitForBlockedAsync(2);
        await stall.CommitAsync(Ct);

        Assert.Null(await first);
        Assert.Equal(isDeactivatedFirst ? Refusal.UnknownPerson : null, await second);
        Assert.False(await db.PushDevices.AnyAsync(device => device.PersonId == nora.Id, Ct));
    }

    [Fact]
    public async Task Turning_push_on_twice_at_once_leaves_one_device()
    {
        for (int race = 0; race < RACES; race++)
        {
            CookieContainer browser = _workspace.Server.CreateSessionBrowser(_huda.Id);
            await Task.WhenAll(PushOn(browser).TurnOnAsync(_phone.Form, Ct), PushOn(browser).TurnOnAsync(_phone.Form, Ct));

            Assert.Single((await PushOn(_huda.Browser).GetAsync(Ct)).Devices);
        }
    }

    [Fact]
    public async Task Two_people_turning_push_on_in_one_browser_at_once_leave_it_on_for_one()
    {
        for (int race = 0; race < RACES; race++)
        {
            await Task.WhenAll(PushOn(_huda.Browser).TurnOnAsync(_phone.Form, Ct), PushOn(_mona.Browser).TurnOnAsync(_phone.Form, Ct));

            Assert.Equal(1, (await StandingAsync(_huda.Browser)).Devices + (await StandingAsync(_mona.Browser)).Devices);
        }
    }

    [Fact]
    public async Task Turning_push_on_past_the_limit_ends_it_on_the_persons_device_used_longest_ago()
    {
        using FakePushDevice monas = new();
        await PushOn(_mona.Browser).TurnOnAsync(monas.Form, Ct);
        await PushOn(_huda.Browser).TurnOnAsync(_phone.Form, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await PushOn(_hudaLaptop).TurnOnAsync(_laptop.Form, Ct);
        await FillAsync(PushDevice.MAX_PER_PERSON - 2);
        await PushOn(_huda.Browser).RenewAsync(_phone.Form, Ct);
        Assert.Equal((true, PushDevice.MAX_PER_PERSON), await StandingAsync(_hudaLaptop));

        CookieContainer added = await TurnOnNewAsync();

        Assert.Equal((true, PushDevice.MAX_PER_PERSON), await StandingAsync(added));
        Assert.True((await StandingAsync(_huda.Browser)).IsOnHere);
        Assert.False((await StandingAsync(_hudaLaptop)).IsOnHere);
        Assert.Equal((true, 1), await StandingAsync(_mona.Browser));
        Assert.False(await PushOn(_hudaLaptop).RenewAsync(_laptop.Form, Ct));
        await PushOn(_hudaLaptop).TurnOnAsync(_laptop.Form, Ct);
        Assert.Equal((true, PushDevice.MAX_PER_PERSON), await StandingAsync(_hudaLaptop));
    }

    [Fact]
    public async Task Turning_push_on_again_at_the_limit_ends_it_nowhere()
    {
        await PushOn(_huda.Browser).TurnOnAsync(_phone.Form, Ct);
        await PushOn(_hudaLaptop).TurnOnAsync(_laptop.Form, Ct);
        await FillAsync(PushDevice.MAX_PER_PERSON - 2);

        await PushOn(_huda.Browser).TurnOnAsync(_phone.Form, Ct);

        Assert.Equal((true, PushDevice.MAX_PER_PERSON), await StandingAsync(_huda.Browser));
        Assert.Equal((true, PushDevice.MAX_PER_PERSON), await StandingAsync(_hudaLaptop));
    }

    [Fact]
    public async Task Browsers_turning_push_on_at_once_stay_within_the_limit_and_keep_it_on()
    {
        await FillAsync(PushDevice.MAX_PER_PERSON - 1);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction stall = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE id = {_huda.Id} FOR NO KEY UPDATE", Ct);

        Task phone = PushOn(_huda.Browser).TurnOnAsync(_phone.Form, Ct);
        Task laptop = PushOn(_hudaLaptop).TurnOnAsync(_laptop.Form, Ct);
        await _workspace.WaitForBlockedAsync(2);
        await stall.CommitAsync(Ct);
        await Task.WhenAll(phone, laptop);

        Assert.Equal((true, PushDevice.MAX_PER_PERSON), await StandingAsync(_huda.Browser));
        Assert.Equal((true, PushDevice.MAX_PER_PERSON), await StandingAsync(_hudaLaptop));
    }

    /// <summary>Turns push on for Huda in <paramref name="count" /> new browsers, a minute apart.</summary>
    private async Task FillAsync(int count)
    {
        for (int added = 0; added < count; added++)
        {
            _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
            await TurnOnNewAsync();
        }
    }

    /// <summary>Turns push on for Huda in a new browser and returns it.</summary>
    private async Task<CookieContainer> TurnOnNewAsync()
    {
        CookieContainer browser = _workspace.Server.CreateSessionBrowser(_huda.Id);
        using FakePushDevice device = new();
        await PushOn(browser).TurnOnAsync(device.Form, Ct);
        return browser;
    }

    private IPushDeviceService PushOn(CookieContainer browser) => _workspace.Server.Api<IPushDeviceService>(browser);

    private Task SignInAsync(CookieContainer browser, TestWorkspace.Member member) =>
        _workspace.Server.Api<ISignInService>(browser).SignInAsync(new PasswordSignIn { Email = member.Email, Password = SetupTests.PASSWORD }, Ct);

    private async Task<(bool IsOnHere, int Devices)> StandingAsync(CookieContainer browser)
    {
        PushSetup setup = await PushOn(browser).GetAsync(Ct);
        return (setup.IsOnHere, setup.Devices.Count);
    }

    private sealed class UserAgentHandler(string userAgent) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
            return base.SendAsync(request, cancellationToken);
        }
    }
}
