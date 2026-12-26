using System.Net;
using Hasana.Application.Push;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.RemoteService;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>When push to a browser stops though nobody turned it off there, and how it starts again.</summary>
[Collection<OrganisationTests>]
public sealed class PushQuietTests(PostgresContainer postgres) : PushTestsBase(postgres)
{
    private static readonly TimeSpan LIMIT = TimeSpan.FromDays(3);
    private static readonly TimeSpan RECHECK = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan HALF_MINUTE = TimeSpan.FromSeconds(30);

    private static readonly ProviderAccount SARA = new("sara-at-provider", "sara@alnoor.example", Name: "Sara Al-Qahtani");

    [Fact]
    public async Task Three_days_after_Hasana_was_last_opened_there_even_a_waiting_notice_is_not_sent()
    {
        await PassAsync(LIMIT - 2 * MINUTE);
        await MentionHudaAsync("in time");
        await PassAsync(MINUTE);
        Assert.Single(Service.MessagesOf(Phone));
        await MentionHudaAsync("too late");
        Assert.Equal(1, await CountWaitingAsync());

        await PassAsync(MINUTE);

        Assert.Equal(1, Service.Asked);
        Assert.Equal(0, await CountWaitingAsync());
        Assert.Equal(2, (await HudaInbox.GetItemsAsync(InboxQueue.Activity, Ct)).Count);
    }

    [Fact]
    public async Task A_quiet_device_is_kept_queues_nothing_and_starts_again_when_Hasana_is_opened_there()
    {
        await PassAsync(LIMIT - SECOND);
        Assert.False(await IsQuietAsync());
        await PassAsync(SECOND);
        Assert.True(await IsQuietAsync());
        await MentionHudaAsync("missed");
        Assert.Equal(0, await CountWaitingAsync());

        Assert.True(await PushOf(Huda).RenewAsync(Phone.Form, Ct));

        Assert.False(await IsQuietAsync());
        await PassAsync(LIMIT - 2 * MINUTE);
        await MentionHudaAsync("again");
        await PassAsync(MINUTE);
        Assert.StartsWith("again", Of(Assert.Single(Service.MessagesOf(Phone)), "body"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_browser_without_a_live_session_does_not_start_push_again()
    {
        CookieContainer signedOut = new();
        signedOut.Add(Huda.Browser.GetAllCookies().Single(cookie => cookie.Name == "hasana.browser"));
        await PassAsync(LIMIT);

        RemoteServiceException refused = await Assert.ThrowsAsync<RemoteServiceException>(() => Workspace.Server.Api<IPushDeviceService>(signedOut).RenewAsync(Phone.Form, Ct));

        Assert.Equal((int)HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.True(await IsQuietAsync());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task A_failed_re_check_stops_push_in_that_browser_at_once_until_the_person_signs_in_there_again(bool isRevoked, bool isLiveUpdates)
    {
        using FakePushDevice phone = new();
        await SignInProviderTests.ConnectAsync(Workspace.Server, Workspace.Admin.Browser);
        CookieContainer browser = new();
        long sara = (await Workspace.Server.SignInThroughProviderAsync(browser, SARA))!.Id;
        await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = ArtId, PersonId = sara, Role = TeamRole.Member }, Ct);
        IPushDeviceService push = Workspace.Server.Api<IPushDeviceService>(browser);
        await push.TurnOnAsync(phone.Form, Ct);
        if (isRevoked)
            Workspace.Server.Provider.Revoke(SARA.Subject);
        else
            Workspace.Server.Provider.IsDown = true;

        await PassAsync(RECHECK - HALF_MINUTE);
        await Mona.AssignAsync(TaskId, sara);
        await PassAsync(HALF_MINUTE);
        await UseEndedSessionAsync(browser, isLiveUpdates);
        await PassAsync(HALF_MINUTE);
        await Mona.AssignAsync(await Mona.QuickAddAsync(ProjectId, "Ink the hero"), sara);
        await PassAsync(MINUTE);
        Assert.Empty(Service.MessagesOf(phone));

        Workspace.Server.Provider.IsDown = false;
        Assert.NotNull(await Workspace.Server.SignInThroughProviderAsync(browser, SARA));
        Assert.True(Assert.Single((await push.GetAsync(Ct)).Devices) is { IsHere: true, IsQuiet: true });
        Assert.True(await push.RenewAsync(phone.Form, Ct));
        await Mona.AssignAsync(await Mona.QuickAddAsync(ProjectId, "Colour the hero"), sara);
        await PassAsync(MINUTE);

        Assert.Contains("Colour the hero", Of(Assert.Single(Service.MessagesOf(phone)), "title"), StringComparison.Ordinal);
    }

    /// <summary>Uses the session in <paramref name="browser" />, as an open page's live updates would or as opening Hasana would, and sees that it ended.</summary>
    private async Task UseEndedSessionAsync(CookieContainer browser, bool isLiveUpdates)
    {
        if (!isLiveUpdates)
        {
            Assert.Null((await Workspace.Server.Api<ISignInService>(browser).GetStateAsync(Ct)).Person);
            return;
        }

        await using HubConnection connection = Workspace.Server.Connect(browser);
        HttpRequestException refused = await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync(Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
    }

    private async Task<bool> IsQuietAsync() => Assert.Single((await PushOf(Huda).GetAsync(Ct)).Devices).IsQuiet;

    private async Task<int> CountWaitingAsync()
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        return await db.NoticeDeliveries.CountAsync(Ct);
    }
}
