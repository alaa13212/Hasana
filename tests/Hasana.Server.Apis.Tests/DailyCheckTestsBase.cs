using System.Text.Json.Nodes;
using Hasana.Application.DailyChecks;
using Hasana.Application.Settings;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Localisation;
using Hasana.Domain.Organisations;
using Hasana.Infrastructure.DailyChecks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>As <see cref="SlackTestsBase" />, with Slack connected, Huda linked and in a channel with someone Hasana does not know; it is 12:00 on a Tuesday in Riyadh, whose work week is Sunday to Thursday.</summary>
public abstract class DailyCheckTestsBase(PostgresContainer postgres) : SlackTestsBase(postgres), IAsyncLifetime
{
    private protected const string CHANNEL = "C0DAILY";
    private protected const string OTHER_CHANNEL = "C0OTHER";
    private protected const string RAMIS_ACCOUNT = "U0RAMI";

    private protected static readonly TimeOnly ONE = new(13, 0);
    private protected static readonly TimeSpan HOUR = TimeSpan.FromHours(1);
    private protected static readonly TimeSpan DAY = TimeSpan.FromDays(1);
    private protected static readonly DateOnly TODAY = new(2026, 12, 8);

    private protected IDailyCheckService Checks => ChecksOf(Workspace.Admin);

    async ValueTask IAsyncLifetime.InitializeAsync()
    {
        await InitializeAsync();
        await ConnectAsync();
        Slack.Accounts[HUDAS_ACCOUNT] = new FakeSlackAccount("Huda in Slack");
        Slack.Accounts[RAMIS_ACCOUNT] = new FakeSlackAccount("Rami Real", "rami");
        Slack.Channels[CHANNEL] = new FakeSlackChannel("daily", [HUDAS_ACCOUNT, RAMIS_ACCOUNT]);
        Slack.Channels[OTHER_CHANNEL] = new FakeSlackChannel("other", [RAMIS_ACCOUNT]);
    }

    private protected IDailyCheckService ChecksOf(TestWorkspace.Member member) => Workspace.Server.Api<IDailyCheckService>(member.Browser);

    /// <summary>Turns Daily checks on and makes one, in English at one o'clock unless it says otherwise.</summary>
    private protected async Task<DailyCheckView> MakeAsync(string channel = CHANNEL, DailyCheckValues? values = null)
    {
        await Checks.TurnAsync(true, Ct);
        long[] before = (await Checks.GetAsync(Ct)).Checks.Select(check => check.Id).ToArray();
        return (await Checks.MakeAsync(New(channel, values), Ct)).Checks.Single(check => !before.Contains(check.Id));
    }

    private protected static NewDailyCheckForm New(string channel = CHANNEL, DailyCheckValues? values = null) =>
        new() { ChannelId = channel, Time = values?.Time ?? ONE, Language = values?.Language ?? Language.ENGLISH, Reasons = values?.Reasons ?? DailyCheckValues.FIRST_REASONS };

    /// <summary>Makes a check in English at <paramref name="time" />.</summary>
    private protected Task<DailyCheckView> MakeAtAsync(TimeOnly time) => MakeAsync(CHANNEL, new DailyCheckValues(time, Language.ENGLISH, DailyCheckValues.FIRST_REASONS));

    /// <summary>Changes the settings of <paramref name="check" />, as it was read, as <paramref name="change" /> says.</summary>
    private protected async Task<DailyCheckView> ChangeAsync(DailyCheckView check, Action<DailyCheckForm> change) =>
        (await Checks.ChangeAsync(Edited(check, change), Ct)).Checks.Single(changed => changed.Id == check.Id);

    /// <summary>The form of <paramref name="check" />, as it was read, with <paramref name="change" /> made to it.</summary>
    private protected static DailyCheckForm Edited(DailyCheckView check, Action<DailyCheckForm> change)
    {
        DailyCheckForm form = DailyCheckForm.From(check);
        change(form);
        return form;
    }

    private protected Task RunAsync() => Workspace.Server.RunCheckAsync<DailyCheckWorker>();

    /// <summary>Lets <paramref name="time" /> go by and makes the reports due then.</summary>
    private protected async Task PassAndRunAsync(TimeSpan time)
    {
        Workspace.Server.Clock.Advance(time);
        await RunAsync();
    }

    /// <summary>Makes a check for a channel whose members need two messages, and gives those members.</summary>
    private protected async Task<string[]> MakeLongAsync()
    {
        string[] members = Enumerable.Range(1, 150).Select(number => $"U{number:000}").ToArray();
        foreach (string member in members)
            Slack.Accounts[member] = new FakeSlackAccount(member);
        Slack.Channels[CHANNEL] = new FakeSlackChannel("daily", members);
        await MakeAsync();
        return members;
    }

    /// <summary>Lets <paramref name="time" /> go by, then makes the reports due then while more passes until it ends.</summary>
    private protected async Task RunWhileTimePassesAsync(TimeSpan time)
    {
        Workspace.Server.Clock.Advance(time);
        await AdvanceUntilAsync(RunAsync());
    }

    /// <summary>Lets time go by until <paramref name="running" /> has ended.</summary>
    private protected async Task AdvanceUntilAsync(Task running)
    {
        while (!running.IsCompleted)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, Ct);
            Workspace.Server.Clock.Advance(TimeSpan.FromMilliseconds(250));
        }

        await running;
    }

    private protected static async Task WaitForAsync(Func<bool> isSo)
    {
        while (!isSo())
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, Ct);
    }

    /// <summary>Lets the process that keeps the check from others count as gone.</summary>
    private protected async Task EndLeaseAsync()
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        await db.DailyChecks.ExecuteUpdateAsync(set => set.SetProperty(check => check.TakenUntil, Workspace.Server.Clock.GetUtcNow()), Ct);
    }

    /// <summary>Asserts that today brings no report any more and the next day brings one.</summary>
    private protected async Task AssertReportsFromNextDayAsync()
    {
        await PassAndRunAsync(HOUR);
        Assert.Empty(ReportsIn());

        await PassAndRunAsync(DAY);
        Assert.Single(ReportsIn());
    }

    private protected IReadOnlyList<JsonObject> ReportsIn(string channel = CHANNEL) => Slack.Messages.Where(message => message["channel"]!.GetValue<string>() == channel).ToList();

    /// <summary>The rows of the table of <paramref name="report" />, each with its cells set apart by a bar.</summary>
    private protected static IReadOnlyList<string> RowsOf(JsonObject report)
    {
        JsonNode table = report["blocks"]!.AsArray()[^1]!;
        Assert.Equal("table", table["type"]!.GetValue<string>());
        return table["rows"]!.AsArray().Select(row => string.Join('|', row!.AsArray().Select(cell =>
        {
            Assert.Equal("raw_text", cell!["type"]!.GetValue<string>());
            return cell["text"]!.GetValue<string>();
        }))).ToList();
    }

    /// <summary>The paragraphs above the table of <paramref name="report" />.</summary>
    private protected static IReadOnlyList<string> OpeningOf(JsonObject report) => report["blocks"]!.AsArray().SkipLast(1).Select(block =>
    {
        Assert.Equal(("section", "mrkdwn"), (block!["type"]!.GetValue<string>(), block["text"]!["type"]!.GetValue<string>()));
        return block["text"]!["text"]!.GetValue<string>();
    }).ToList();

    /// <summary>Has <paramref name="account" /> post in the channel now, unless <paramref name="more" /> of what Slack says of a message has another time.</summary>
    private protected void PostInSlack(string? account, JsonObject? more = null)
    {
        JsonObject message = more ?? [];
        message["type"] = "message";
        message["ts"] ??= FakeSlack.TimeOf(Workspace.Server.Clock.GetUtcNow());
        message["text"] ??= "Drawing the hero";
        if (account is not null)
            message["user"] = account;
        Slack.Posted.Enqueue((CHANNEL, message));
    }

    /// <summary>The changes to <paramref name="setting" /> in the change list, oldest first.</summary>
    private protected async Task<IReadOnlyList<(string From, string To)>> ChangesOfAsync(OrganisationSetting setting) =>
        (await Workspace.Server.Api<IOrganisationSettingsService>(Workspace.Admin.Browser).GetChangesAsync(Ct)).Where(change => change.Setting == setting).Reverse()
        .Select(change => (string.Join(' ', change.From), string.Join(' ', change.To))).ToList();
}
