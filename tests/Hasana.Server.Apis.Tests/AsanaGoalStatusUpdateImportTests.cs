using Hasana.Application.ActivityGrids;
using Hasana.Application.Goals;
using Hasana.Application.HomePages;
using Hasana.Application.Inbox;
using Hasana.Application.Likes;
using Hasana.Domain.Goals;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Goals;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The Status updates the goals of the crawl arrive with, how closed ones arrive, and when open ones remind their owner.</summary>
[Collection<OrganisationTests>]
public sealed class AsanaGoalStatusUpdateImportTests(PostgresContainer postgres) : AsanaGoalImportTestsBase(postgres)
{
    private const string LINA = "\"author\":{\"gid\":\"600\",\"name\":\"Lina Haddad\"}";

    private const string AT_120 = """{"unit":"none","progress_source":"manual","initial_number_value":0,"target_number_value":200,"current_number_value":120}""";

    private static readonly GoalStanding FINAL = new(new GoalMeasure(GoalMeasureKind.Number, string.Empty, 0, 200), 120);

    private IGoalStatusUpdateService Updates => Workspace.Server.Api<IGoalStatusUpdateService>(Workspace.Admin.Browser);

    [Fact]
    public async Task Status_updates_arrive_with_their_author_date_and_status_marked_From_Asana_and_without_progress_and_no_activity_counts_them()
    {
        Offer("6001", AT_120);
        Post("6001", $$"""{"title":"Week 1","status_type":"on_track","text":"All well.","created_at":"{{Day(1)}}",{{LINA}}}""",
            $$"""{"title":"Week 2","status_type":"at_risk","text":"Late.","created_at":"{{Day(8)}}","author":{"gid":"11","name":"Omar Said"} }""",
            $$"""{"title":"Week 3","status_type":"on_hold","text":"","created_at":"{{Day(15)}}",{{LINA}}}""",
            $$"""{"title":"{{new string('t', 201)}}","status_type":"off_track","text":"","created_at":"{{Day(22)}}",{{LINA}}}""");

        await ImportAsync();

        GoalStatusUpdateList list = await Updates.GetStatusUpdatesAsync(await GoalIdAsync("Grow"), Ct);
        Assert.Equal((GoalStatus.OffTrack, 200, true, false), (list.Latest!.Summary.Value, list.Latest.Summary.Title.Length, list.Latest.Summary.IsImported, list.Latest.IsClosing));
        Assert.Null(list.Latest.Progress);
        Assert.Equal([("Week 2", GoalStatus.AtRisk, null, At(8), true), ("Week 1", GoalStatus.OnTrack, "Lina Haddad", At(1), true)],
            list.Earlier.Select(update => (update.Title, update.Value, update.Author?.Name, update.PostedAt, update.IsImported)));
        Assert.Equal([("Grow", ImportReportKind.StatusUpdateAuthorDropped, "Omar Said"), ("Grow", ImportReportKind.StatusUpdateDropped, "Week 3"), ("Grow", ImportReportKind.StatusUpdateShortened, new string('t', 201))],
            (await GoalEntriesAsync()).OrderBy(entry => entry.Kind.ToString(), StringComparer.Ordinal));
        ActivityGridView grid = await Workspace.Server.Api<IActivityGridService>(Lead.Browser).GetAsync(new ActivityGridQuery { Subject = new ActivityGridSubject(ActivityGridSubjectKind.Team, await TeamIdAsync("Art")) }, Ct);
        Assert.Empty(grid.Days);
        Assert.Empty((await Workspace.Server.Api<IRecentActivityService>(Lead.Browser).GetAsync(new RecentActivityQuery(), Ct)).Items);
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.False(await db.InboxItems.AnyAsync(item => item.GoalId != null, Ct));
        Assert.False(await db.GoalActivities.AnyAsync(Ct));
    }

    [Theory]
    [InlineData("achieved", GoalStatus.Achieved)]
    [InlineData("partial", GoalStatus.PartlyAchieved)]
    [InlineData("missed", GoalStatus.Missed)]
    [InlineData("dropped", GoalStatus.Dropped)]
    public async Task A_closed_goal_arrives_closed_by_its_last_update_with_the_result_and_its_final_figure(string status, GoalStatus result)
    {
        Offer("6001", AT_120);
        Crawl.DescribeGoal("6001", $$"""{"status":"{{status}}"}""");
        Post("6001", $$"""{"title":"Going","status_type":"on_track","text":"","created_at":"{{Day(1)}}",{{LINA}}}""", $$"""{"title":"Over","status_type":"{{status}}","text":"","created_at":"{{Day(8)}}",{{LINA}}}""");

        await ImportAsync();

        long goal = await GoalIdAsync("Grow");
        GoalStatusUpdateList list = await Updates.GetStatusUpdatesAsync(goal, Ct);
        Assert.Equal(("Over", result, true, FINAL, At(8)), (list.Latest!.Summary.Title, list.Latest.Summary.Value, list.Latest.IsClosing, list.Latest.Progress, list.Latest.Summary.PostedAt));
        Assert.Null((await Updates.GetStatusUpdateAsync(Assert.Single(list.Earlier).Id, Ct)).Progress);
        GoalDetail detail = await DetailAsync("Grow");
        Assert.Equal((result, StatusCadence.Off), (detail.Status, detail.StatusCadence));
        Assert.Equal((FINAL.Measure, (decimal?)120), await ProgressAsync("Grow"));
        Assert.DoesNotContain(await GoalEntriesAsync(), entry => entry.Kind == ImportReportKind.GoalClosingDayMissing);
    }

    [Fact]
    public async Task A_goal_closed_in_Asana_without_an_update_that_says_so_arrives_closed_with_what_Asana_worked_out_last()
    {
        Offer("6001", """{"unit":"percentage","progress_source":"subgoal_progress","current_number_value":0.62,"current_display_value":"62%"}""");
        Crawl.DescribeGoal("6001", """{"status":"partial"}""");
        Post("6001", $$"""{"title":"Going","status_type":"on_track","text":"","created_at":"{{Day(1)}}",{{LINA}}}""");

        await ImportAsync();

        GoalStatusUpdateView closing = (await Updates.GetStatusUpdatesAsync(await GoalIdAsync("Grow"), Ct)).Latest!;
        Assert.Equal((GoalStatus.PartlyAchieved, true, false, string.Empty), (closing.Summary.Value, closing.IsClosing, closing.Summary.IsImported, closing.Summary.Title));
        Assert.Null(closing.Summary.Author);
        Assert.Equal([("Grow", ImportReportKind.GoalClosingDayMissing, null)], await GoalEntriesAsync());
        Assert.Equal((GoalMeasure.AverageOf(GoalMeasureKind.SubgoalAverage), (decimal?)62), await ProgressAsync("Grow"));

        await Workspace.Server.Api<IGoalStatusUpdateService>(Lead.Browser).ReopenAsync(await GoalIdAsync("Grow"), Ct);
        Assert.Equal(GoalStatus.OnTrack, (await DetailAsync("Grow")).Status);
    }

    [Fact]
    public async Task An_open_goal_that_posted_is_reminded_monthly_from_the_first_full_month_after_the_import_and_one_that_never_did_is_not()
    {
        Crawl.OfferGoals(("6001", "Grow", "Art", []), ("6002", "Silent", "Art", []));
        foreach (string goal in new[] { "6001", "6002" })
            Crawl.DescribeGoal(goal, """{"due_on":"2027-12-31","owner":{"gid":"600","name":"Lina Haddad"}}""");
        Post("6001", $$"""{"title":"Week 1","status_type":"on_track","text":"","created_at":"{{Day(1)}}",{{LINA}}}""");

        await ImportAsync();

        Assert.Equal((StatusCadence.Monthly, StatusCadence.Off), ((await DetailAsync("Grow")).StatusCadence, (await DetailAsync("Silent")).StatusCadence));
        await CheckOnAsync(new DateOnly(2026, 12, 31));
        Assert.Empty(await RemindedOfAsync());
        await CheckOnAsync(new DateOnly(2027, 1, 31));
        Assert.Equal([await GoalIdAsync("Grow")], await RemindedOfAsync());
    }

    [Fact]
    public async Task Likes_come_with_the_Status_updates_of_projects_and_goals_those_of_people_who_left_Asana_too_but_their_updates_stay_by_a_former_user()
    {
        Offer("6001", AT_120);
        const string likes = """ "likes":[{"gid":"1","user":{"gid":"600","name":"Lina Haddad"}},{"gid":"2","user":{"gid":"601","name":"Nour Aziz"}},{"gid":"3","user":{"gid":"11","name":"Omar Said"}},{"gid":"4","user":{"gid":"600","name":"Lina Haddad"}}]""";
        string update = $$"""{"title":"Week 1","status_type":"on_track","text":"","created_at":"{{Day(1)}}","author":{"gid":"11","name":"Omar Said"},{{likes}}}""";
        Post("6001", update);
        Post("1001", update);

        await ImportAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        long ofGoal = await db.GoalStatusUpdates.Select(row => row.Id).SingleAsync(Ct);
        LikesView seen = (await Workspace.Server.Api<IGoalStatusUpdateService>(Lead.Browser).GetStatusUpdateAsync(ofGoal, Ct)).Likes;
        Assert.True(seen.IsLiked);
        Assert.Equal(["Lina Haddad", "Nour Aziz", "Omar Said"], seen.Names.Order());
        Assert.Equal(["Lina Haddad", "Nour Aziz", "Omar Said"], await db.StatusUpdateLikes.OrderBy(like => like.Person.Name).Select(like => like.Person.Name).ToListAsync(Ct));
        Assert.NotNull((await db.People.SingleAsync(person => person.Name == "Omar Said", Ct)).DeactivatedAt);
        Assert.Equal((null, null), (await db.GoalStatusUpdates.Select(row => row.AuthorId).SingleAsync(Ct), await db.StatusUpdates.Select(row => row.AuthorId).SingleAsync(Ct)));
    }

    [Fact]
    public async Task A_goal_loaded_again_after_its_load_broke_off_has_each_update_and_like_once()
    {
        Offer("6001", AT_120);
        Crawl.DescribeGoal("6001", """{"status":"missed"}""");
        Crawl.Asana.Changed["goal_relationships/6001"] = """{"data":[{"gid":"1","supporting_resource":{"gid":"1001","resource_type":"project","name":"Spring release"}}]}""";
        Post("6001", $$"""{"title":"Over","status_type":"missed","text":"","created_at":"{{Day(1)}}",{{LINA}},"likes":[{"gid":"1","user":{"gid":"600","name":"Lina Haddad"} }]}""");
        Staff();
        await Crawl.CrawlAsync();
        await LoadTrialAsync(await TrialAsync("Spring release"));

        await Crawl.RunAsync(await BreakOffAsync("Grow"));
        await Crawl.UntilLoadedAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal((1, 1, 1), (await db.Goals.CountAsync(goal => goal.ClosingUpdateId != null, Ct), await db.GoalStatusUpdates.CountAsync(Ct), await db.GoalStatusUpdateLikes.CountAsync(Ct)));

        await Crawl.Load.RemoveTrialAsync(Ct);
        Assert.Equal((0, 0, 0), (await db.Goals.CountAsync(Ct), await db.GoalStatusUpdates.CountAsync(Ct), await db.GoalStatusUpdateLikes.CountAsync(Ct)));
    }

    private static string Day(int day) => $"2026-03-{day:00}T09:00:00.000Z";

    private static DateTimeOffset At(int day) => new(2026, 3, day, 9, 0, 0, TimeSpan.Zero);

    private void Offer(string gid, string metric)
    {
        Crawl.OfferGoals((gid, "Grow", "Art", []));
        Measure(gid, metric);
    }

    private void Post(string gid, params string[] updates) => Crawl.Asana.Changed[$"status_updates/{gid}"] = $$"""{"data":[{{string.Join(',', updates)}}]}""";

    private void Staff() => Crawl.Staff([("600", "Lina Haddad", Lead.Email), ("601", "Nour Aziz", "nour@example.com")]);

    private async Task ImportAsync()
    {
        Staff();
        await Crawl.CrawlAsync();
        await Crawl.LoadEverythingAsync();
    }

    private async Task<GoalDetail> DetailAsync(string goal) => await Workspace.Server.Api<IGoalService>(Workspace.Admin.Browser).GetGoalAsync(await GoalIdAsync(goal), Ct);

    private async Task CheckOnAsync(DateOnly day)
    {
        Workspace.Server.Clock.SetUtcNow(new DateTimeOffset(day.ToDateTime(new TimeOnly(6, 0)), TimeSpan.Zero));
        await Workspace.Server.RunCheckAsync<GoalReminderWorker>();
    }

    /// <summary>The goals whose Status updates Lina was told are due.</summary>
    private async Task<IReadOnlyList<long?>> RemindedOfAsync() =>
        (await Workspace.Server.Api<IInboxService>(Workspace.Server.CreateSessionBrowser(Lead.Id)).GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Where(item => item.Kind == NoticeKind.GoalStatusUpdateDue).Select(item => item.GoalId).ToList();
}
