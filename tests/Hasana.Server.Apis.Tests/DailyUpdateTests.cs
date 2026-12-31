using System.Text.Json.Nodes;
using Hasana.Application.Tasks;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Localisation;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Who posted in the channel that day, and whom the report mentions.</summary>
public sealed class DailyUpdateTests(PostgresContainer postgres) : DailyCheckTestsBase(postgres)
{
    private const string LEAD = "👀 Something still needs you today; see your row below:";
    private const string HUDA = $"<@{HUDAS_ACCOUNT}>";
    private const string RAMI = $"<@{RAMIS_ACCOUNT}>";
    private const MentionReason ALL = MentionReason.NoDailyUpdate | MentionReason.NoFutureDue | MentionReason.Overdue;

    [Theory]
    [InlineData("""{ "text": "Drawing the hero" }""")]
    [InlineData("""{ "text": "", "files": [{ "id": "F1" }] }""")]
    [InlineData("""{ "text": "", "subtype": "file_share", "files": [{ "id": "F1", "mimetype": "image/png" }] }""")]
    [InlineData("""{ "text": "is drawing", "subtype": "me_message" }""")]
    public async Task Any_message_in_the_channel_ticks_its_author_known_or_not(string message)
    {
        PostInSlack(HUDAS_ACCOUNT, Parse(message));
        PostInSlack(RAMIS_ACCOUNT, Parse(message));

        Assert.Equal([("Huda Karim", "0|0|❌|✅"), ("rami", "–|–|–|✅")], await UpdatesAsync());
    }

    [Fact]
    public async Task A_message_that_starts_a_thread_ticks_its_author()
    {
        PostInSlack(HUDAS_ACCOUNT);
        JsonObject message = Slack.Posted.Single().Message;
        message["thread_ts"] = message["ts"]!.GetValue<string>();

        Assert.Equal(("Huda Karim", "0|0|❌|✅"), (await UpdatesAsync())[0]);
    }

    [Theory]
    [InlineData("""{ "thread_ts": "1700000000.000100" }""")]
    [InlineData("""{ "thread_ts": "1700000000.000100", "subtype": "thread_broadcast" }""")]
    [InlineData("""{ "subtype": "channel_join" }""")]
    [InlineData("""{ "subtype": "channel_topic" }""")]
    [InlineData("""{ "subtype": "tombstone" }""")]
    [InlineData("""{ "subtype": "bot_message", "bot_id": "B01" }""")]
    [InlineData("""{ "bot_id": "B01" }""")]
    public async Task Replies_lines_of_Slack_and_messages_of_bots_tick_nobody(string message)
    {
        PostInSlack(HUDAS_ACCOUNT, Parse(message));
        PostInSlack(null, Parse(message));

        Assert.Equal(("Huda Karim", "0|0|❌|❌"), (await UpdatesAsync())[0]);
    }

    [Theory]
    [InlineData("Pacific/Kiritimati")]
    [InlineData("Pacific/Honolulu")]
    public async Task The_day_starts_in_the_time_zone_of_the_organisation(string timeZone)
    {
        await ChangeSettingsAsync(form => (form.TimeZone, form.WorkWeek) = (timeZone, Enum.GetValues<DayOfWeek>()));
        DateTimeOffset midnight = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);
        PostInSlack(RAMIS_ACCOUNT, new JsonObject { ["ts"] = FakeSlack.TimeOf(midnight - SECOND) });
        PostInSlack(HUDAS_ACCOUNT, new JsonObject { ["ts"] = FakeSlack.TimeOf(midnight) });
        await MakeAtAsync(new TimeOnly(23, 30));

        await PassAndRunAsync(TimeSpan.FromMinutes(30));

        Assert.Equal(["✅", "❌"], RowsOf(Assert.Single(ReportsIn())).Skip(1).Select(row => row.Split('|')[^1]));
    }

    [Fact]
    public async Task Messages_Slack_gives_in_several_pages_are_all_read()
    {
        Slack.PageSize = 2;
        PostInSlack(HUDAS_ACCOUNT);
        for (int number = 0; number < 6; number++)
            PostInSlack("U0ELSE");

        Assert.Equal(("Huda Karim", "0|0|❌|✅"), (await UpdatesAsync())[0]);
        Assert.Equal(4, Slack.Calls.Count(method => method == "conversations.history"));
    }

    [Fact]
    public async Task Without_the_permission_to_see_messages_no_report_goes_out_and_the_page_names_it()
    {
        Slack.Permissions = Slack.Permissions.Where(permission => permission != "channels:history").ToList();
        await MakeAsync();

        await PassAndRunAsync(HOUR);

        Assert.Empty(ReportsIn());
        Assert.True(Assert.Single((await Checks.GetAsync(Ct)).Checks).DidLastRunFail);
        Assert.Equal(["channels:history"], await Checks.FindMissingPermissionsAsync(Ct));
        Assert.Null((await Connection.GetSettingsAsync(Ct)).Connection!.Problem);
    }

    [Theory]
    [InlineData(MentionReason.NoDailyUpdate, $"{LEAD} {RAMI}")]
    [InlineData(MentionReason.NoFutureDue, $"{LEAD} {HUDA}")]
    [InlineData(MentionReason.Overdue, $"{LEAD} {HUDA}")]
    [InlineData(ALL, $"{LEAD} {HUDA} {RAMI}")]
    [InlineData(MentionReason.None, null)]
    public async Task Those_with_a_chosen_reason_are_mentioned_once_in_one_line_and_nobody_else(MentionReason reasons, string? expected)
    {
        await MakeHudaLateAsync();
        PostInSlack(HUDAS_ACCOUNT);

        Assert.Equal(expected is null ? [] : [expected], OpeningOf(await ReportAsync(Language.ENGLISH, reasons)));
    }

    [Theory]
    [InlineData("en", MentionReason.NoDailyUpdate, "🎉 Well done, everyone! Every daily update is in.")]
    [InlineData("en", MentionReason.NoFutureDue | MentionReason.Overdue, "🎉 Well done, everyone! Work is planned for today or later. No overdue tasks.")]
    [InlineData("en", ALL, "🎉 Well done, everyone! Every daily update is in. Work is planned for today or later. No overdue tasks.")]
    [InlineData("ar", MentionReason.Overdue, "🎉 أحسنتم جميعًا! لا مهام متأخرة.")]
    [InlineData("ar", ALL, "🎉 أحسنتم جميعًا! وصلت كل التحديثات اليومية. العمل مخطط له اليوم أو لاحقًا. لا مهام متأخرة.")]
    [InlineData("en", MentionReason.None, null)]
    public async Task When_nobody_has_a_chosen_reason_the_line_praises_everyone_for_those_reasons_alone(string code, MentionReason reasons, string? expected)
    {
        await Huda.QuickAddAsync(new QuickAddForm { ProjectId = ProjectId, Name = "Sketch", OwnDueDate = TODAY });
        PostInSlack(HUDAS_ACCOUNT);
        PostInSlack(RAMIS_ACCOUNT);

        JsonObject report = await ReportAsync(Language.Find(code)!, reasons);

        Assert.Equal(expected is null ? [] : [expected], OpeningOf(report));
        Assert.Equal(3, RowsOf(report).Count);
        Assert.DoesNotContain("<@", report.ToJsonString().Replace("\\u003C", "<", StringComparison.OrdinalIgnoreCase), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_line_is_in_the_language_of_the_check() =>
        Assert.Equal([$"👀 ما زال هناك ما ينتظركم اليوم، انظروا صفوفكم أدناه: {HUDA} {RAMI}"], OpeningOf(await ReportAsync(Language.ARABIC, MentionReason.NoDailyUpdate)));

    [Fact]
    public async Task An_update_posted_after_the_report_changes_nothing_in_it()
    {
        string before = (await ReportAsync(Language.ENGLISH, ALL)).ToJsonString();

        PostInSlack(HUDAS_ACCOUNT);
        await PassAndRunAsync(HOUR);

        Assert.Equal(before, Assert.Single(Slack.Messages).ToJsonString());
    }

    [Fact]
    public async Task A_large_channel_is_mentioned_above_the_first_table_alone_each_member_once()
    {
        string[] members = Enumerable.Range(1, 250).Select(number => $"U0MEMBER{number:000}").ToArray();
        foreach (string member in members)
            Slack.Accounts[member] = new FakeSlackAccount(member);
        Slack.Channels[CHANNEL] = new FakeSlackChannel("daily", members);
        await MakeAsync();
        await RunWhileTimePassesAsync(HOUR);

        IReadOnlyList<string> opening = OpeningOf(ReportsIn()[0]);
        Assert.All(opening, paragraph => Assert.InRange(paragraph.Length, 1, 3_000));
        Assert.Equal(members.Select(member => $"<@{member}>"), string.Join(' ', opening).Split(' ').Where(word => word.StartsWith('<')).Order());
        Assert.Equal(3, ReportsIn().Count);
        Assert.All(ReportsIn().Skip(1), report => Assert.Empty(OpeningOf(report)));
    }

    [Fact]
    public async Task What_people_write_and_who_posted_is_neither_stored_nor_logged_and_no_personal_message_goes_out()
    {
        const string words = "Zanzibar waterfalls";
        const string poster = "U0ZANZIBAR";
        const string channelName = "zanzibar-daily";
        Slack.Accounts[poster] = new FakeSlackAccount("Zara");
        Slack.Channels[CHANNEL] = new FakeSlackChannel(channelName, [HUDAS_ACCOUNT, poster]);
        PostInSlack(poster, new JsonObject { ["text"] = words });
        Assert.Contains("Zara|–|–|–|✅", RowsOf(await ReportAsync(Language.ENGLISH, ALL)));

        await using HasanaDbContext db = Workspace.OpenDatabase();
        string stored = await db.Database.SqlQueryRaw<string>("""
                                                              SELECT string_agg(query_to_xml(format('SELECT kept::text AS kept FROM %I kept', tablename), true, false, '')::text, '') AS "Value"
                                                              FROM pg_tables WHERE schemaname = 'public'
                                                              """).SingleAsync(Ct);
        Assert.Contains(channelName, stored, StringComparison.Ordinal);
        Assert.All([words, poster], secret => Assert.DoesNotContain(secret, stored, StringComparison.Ordinal));
        Assert.All([words, poster], secret => Assert.False(Workspace.Server.Log.Has(secret)));
        Assert.All(Slack.Messages, message => Assert.Equal(CHANNEL, message["channel"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Someone_the_check_skips_is_not_mentioned()
    {
        await ChangeAsync(await MakeAsync(), form => form.LeftOut = [new ChannelMember(RAMIS_ACCOUNT, string.Empty)]);

        await PassAndRunAsync(HOUR);

        Assert.Equal([$"{LEAD} {HUDA}"], OpeningOf(Assert.Single(ReportsIn())));
    }

    private static JsonObject Parse(string message) => JsonNode.Parse(message)!.AsObject();

    /// <summary>The report of a check made now in <paramref name="language" /> that mentions people for <paramref name="reasons" />.</summary>
    private async Task<JsonObject> ReportAsync(Language language, MentionReason reasons)
    {
        await MakeAsync(CHANNEL, new DailyCheckValues(ONE, language, reasons));
        await PassAndRunAsync(HOUR);
        return Assert.Single(ReportsIn());
    }

    /// <summary>The rows of the report of a check made now, each as the name and the rest.</summary>
    private async Task<IReadOnlyList<(string Name, string Figures)>> UpdatesAsync() =>
        RowsOf(await ReportAsync(Language.ENGLISH, DailyCheckValues.FIRST_REASONS)).Skip(1).Select(row => row.Split('|', 2)).Select(row => (row[0], row[1])).ToList();

    /// <summary>Gives Huda one open task, due yesterday.</summary>
    private async Task MakeHudaLateAsync()
    {
        long task = await Huda.QuickAddOwnAsync(ProjectId, "Sketch");
        await using HasanaDbContext db = Workspace.OpenDatabase();
        await db.Tasks.Where(item => item.Id == task).ExecuteUpdateAsync(set => set.SetProperty(item => item.DueDate, TODAY.AddDays(-1)), Ct);
    }
}
