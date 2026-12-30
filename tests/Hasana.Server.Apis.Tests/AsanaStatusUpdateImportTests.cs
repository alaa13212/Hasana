using Hasana.Application.ActivityGrids;
using Hasana.Application.HomePages;
using Hasana.Application.Agents;
using Hasana.Application.Import;
using Hasana.Application.Jobs;
using Hasana.Application.Projects;
using Hasana.Domain.Agents;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Import;
using Hasana.Infrastructure.Projects;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>The status updates an imported Delivery project arrives with, the Status cadence they give it and what the Import report says of them.</summary>
public sealed class AsanaStatusUpdateImportTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string UPDATES = "status_updates/1001";

    private const string LINA = "\"author\":{\"gid\":\"600\",\"name\":\"Lina Haddad\"}";

    private static readonly DateOnly FIRST_DUE = new(2026, 12, 31);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private AsanaCrawlDriver _crawl = null!;
    private TestWorkspace.Member _lead = null!;

    private IStatusUpdateService Updates => _workspace.Server.Api<IStatusUpdateService>(_lead.Browser);

    public async ValueTask InitializeAsync()
    {
        (_workspace, _crawl, _lead) = await AsanaCrawlDriver.StartWithArtTeamAsync(postgres);
        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("600", "Lina Haddad", _lead.Email), ("601", "Nour Aziz", "nour@example.com")]);
        _crawl.Asana.Changed["projects/1001/tasks"] = """{"data":[]}""";
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Status_updates_arrive_with_their_Asana_time_author_and_folded_sections_marked_as_imported_and_without_progress()
    {
        long project = await ImportAsync();

        StatusUpdateList list = await Updates.GetStatusUpdatesAsync(project, Ct);

        StatusUpdateView latest = list.Latest!;
        Assert.Equal(("Week 12", StatusUpdateValue.AtRisk, true, false, At(20)), (latest.Summary.Title, latest.Summary.Value, latest.Summary.IsImported, latest.Summary.IsEdited, latest.Summary.PostedAt));
        Assert.Null(latest.Progress);
        Assert.Null(latest.Summary.Author);
        Assert.Equal("**Summary**\n\nThe hero is late.\\\nSee https://app.asana.com/0/1001/2001\n\n**What's blocked**\n\n- Print waits for the hero", latest.CurrentProgress);
        Assert.Equal("Ship \\*poster\\*\\\nCall Lina", latest.NextSteps);
        StatusUpdateSummary earlier = Assert.Single(list.Earlier);
        Assert.Equal(("Week 11", StatusUpdateValue.OnTrack, true, _lead.Id, At(13)), (earlier.Title, earlier.Value, earlier.IsImported, earlier.Author!.Id, earlier.PostedAt));
        Assert.Equal((string.Empty, "All well."), ((await Updates.GetStatusUpdateAsync(earlier.Id, Ct)).NextSteps, (await Updates.GetStatusUpdateAsync(earlier.Id, Ct)).CurrentProgress));
        ActivityGridView grid = await _workspace.Server.Api<IActivityGridService>(_lead.Browser).GetAsync(new ActivityGridQuery { Subject = new ActivityGridSubject(ActivityGridSubjectKind.Project, project) }, Ct);
        Assert.Empty(grid.Days);
        Assert.Empty((await _workspace.Server.Api<IRecentActivityService>(_lead.Browser).GetAsync(new RecentActivityQuery(), Ct)).Items);
    }

    [Fact]
    public async Task Sections_fold_in_any_order_and_a_heading_with_nothing_under_it_and_the_lines_of_dashes_go()
    {
        const string text = @"Before all\n\nNEXT STEPS \nPrint\n\n--------------------\nWhat’s blocked\n\nWhat we've accomplished\nHero\n\nRisks\nNone\n\nNext steps\nPost it";
        Post($$"""{"title":"Mixed","status_type":"on_track","text":"{{text}}","created_at":"{{Day(1)}}",{{LINA}}}""");

        StatusUpdateView update = (await Updates.GetStatusUpdatesAsync(await ImportAsync(), Ct)).Latest!;

        Assert.Equal("Before all\n\n**What we've accomplished**\n\nHero\n\nRisks\\\nNone", update.CurrentProgress);
        Assert.Equal("Print\n\nPost it", update.NextSteps);
    }

    [Fact]
    public async Task A_line_wholly_in_bold_starts_a_section_of_the_current_progress_and_a_heading_may_end_in_a_colon()
    {
        const string text = @"Next steps:\nShip\nNot only *this*\nBudget & *cost*\nOver by 10%\nWhat's blocked:\nPrint\nAll else is well";
        const string html = @"<body><strong>Next steps:</strong>\nShip\nNot only <strong>*this*</strong>\n<strong>Budget &amp; <em>*cost*</em></strong>\nOver by 10%\n<strong>What's blocked:</strong>\n<ul><li><strong>Print</strong></li></ul><strong>All else is well</strong></body>";
        Post($$"""{"title":"Bold","status_type":"on_track","text":"{{text}}","html_text":"{{html}}","created_at":"{{Day(1)}}",{{LINA}}}""");

        StatusUpdateView update = (await Updates.GetStatusUpdatesAsync(await ImportAsync(), Ct)).Latest!;

        Assert.Equal("Ship\\\nNot only \\*this\\*", update.NextSteps);
        Assert.Equal("**Budget & \\*cost\\***\n\nOver by 10%\n\n**What's blocked:**\n\nPrint\n\n**All else is well**", update.CurrentProgress);
    }

    [Fact]
    public async Task Lists_arrive_as_lists_also_right_under_a_line_in_updates_and_descriptions()
    {
        const string text = @"Left:\n- Hero\n- Print\nand proofs\n- Post\n\nOrder:\n1. Hero\n2. Print\n\nYears\n2. Not a list";
        const string markdown = "Left:\n- Hero\n- Print\\\nand proofs\n- Post\n\nOrder:\n1. Hero\n2. Print\n\nYears\\\n2. Not a list";
        Post($$"""{"title":"Lists","status_type":"on_track","text":"{{text}}","created_at":"{{Day(1)}}",{{LINA}}}""");
        _crawl.Fill("1001", $$"""[{"gid":"2001","name":"Build the hero","completed":false,"num_subtasks":0,"notes":"{{text}}"}]""");

        StatusUpdateView update = (await Updates.GetStatusUpdatesAsync(await ImportAsync(), Ct)).Latest!;

        Assert.Equal(markdown, update.CurrentProgress);
        Assert.Equal((5, 1, 1), (Count("<li>"), Count("<ul dir=\"ltr\">"), Count("<ol dir=\"ltr\">")));
        Assert.DoesNotContain('\\', update.CurrentProgressHtml);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(markdown, (await db.Tasks.SingleAsync(Ct)).Description);

        int Count(string tag) => update.CurrentProgressHtml.Split(tag).Length - 1;
    }

    [Fact]
    public async Task Checklists_arrive_as_plain_lists_without_their_ticks_in_updates_descriptions_and_comments()
    {
        const string text = @"Left:\n- [ ] Hero\n- [x] Print\n- [ ]\n1. [X] Post\n[ ] Not a list\n- [y] Nor a tick\n- [ ] 12. March\n- [ ] - dash";
        const string markdown = "Left:\n- Hero\n- Print\n- \n1. Post\\\n\\[ \\] Not a list\n- \\[y\\] Nor a tick\n- 12\\. March\n- \\- dash";
        Post($$"""{"title":"Lists","status_type":"on_track","text":"{{text}}","created_at":"{{Day(1)}}",{{LINA}}}""");
        _crawl.Fill("1001", $$"""[{"gid":"2001","name":"Build the hero","completed":false,"num_subtasks":0,"notes":"{{text}}"}]""");
        _crawl.Asana.Changed["tasks/2001/stories"] = $$"""{"data":[{"gid":"4005","type":"comment","text":"{{text}}","created_by":{"gid":"600","name":"Lina Haddad"} }]}""";

        StatusUpdateView update = (await Updates.GetStatusUpdatesAsync(await ImportAsync(), Ct)).Latest!;

        Assert.Equal(markdown, update.CurrentProgress);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(markdown, (await db.Tasks.SingleAsync(Ct)).Description);
        Assert.Equal(markdown, (await db.Comments.SingleAsync(Ct)).Body);
    }

    [Fact]
    public async Task A_title_cut_within_an_emoji_loses_all_of_it()
    {
        string title = new('t', 199);
        Post($$"""{"title":"{{title}}😀","status_type":"on_track","text":"","created_at":"{{Day(1)}}",{{LINA}}}""");

        Assert.Equal(title, (await Updates.GetStatusUpdatesAsync(await ImportAsync(), Ct)).Latest!.Summary.Title);
    }

    [Fact]
    public async Task The_six_values_arrive_one_to_one_and_an_update_with_another_is_listed_as_dropped()
    {
        string[] statuses = ["on_track", "at_risk", "off_track", "on_hold", "complete", "dropped", "achieved"];
        Post(statuses.Select((status, index) => $$"""{"title":"{{status}}","status_type":"{{status}}","text":"Said","created_at":"{{Day(index + 1)}}",{{LINA}}}""").ToArray());

        long project = await ImportAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(
            [("on_track", StatusUpdateValue.OnTrack), ("at_risk", StatusUpdateValue.AtRisk), ("off_track", StatusUpdateValue.OffTrack), ("on_hold", StatusUpdateValue.OnHold), ("complete", StatusUpdateValue.Complete), ("dropped", StatusUpdateValue.Dropped)],
            (await db.StatusUpdates.Where(update => update.ProjectId == project).OrderBy(update => update.PostedAt).ToListAsync(Ct)).Select(update => (update.Title, update.Value)));
        Assert.Equal([(ImportReportKind.StatusUpdateCommentsLeftOut, string.Empty, null, null), (ImportReportKind.StatusUpdateDropped, "Spring release", "achieved", new DateOnly(2025, 3, 7))], await LossesAsync());
        Assert.Null((await db.Projects.SingleAsync(Ct)).CompletedAt);
    }

    [Fact]
    public async Task An_author_Asana_names_no_more_or_no_longer_lists_is_a_Former_Asana_user_and_no_person_is_made_for_them()
    {
        Post(
            $$"""{"title":"Nobody","status_type":"on_track","text":"","author":null,"created_by":null,"created_at":"{{Day(1)}}"}""",
            $$"""{"title":"Gone","status_type":"on_track","text":"","author":{"gid":"11","name":"Omar Said"},"created_at":"{{Day(2)}}"}""",
            $$"""{"title":"Gone again","status_type":"on_track","text":"","author":{"gid":"11","name":"Omar Said"},"created_at":"{{Day(3)}}"}""",
            $$"""{"title":"Listed","status_type":"on_track","text":"","author":null,"created_by":{"gid":"601","name":"Nour Aziz"},"created_at":"{{Day(4)}}"}""");

        long project = await ImportAsync();

        StatusUpdateList list = await Updates.GetStatusUpdatesAsync(project, Ct);
        Assert.Equal("Nour Aziz", list.Latest!.Summary.Author!.Name);
        Assert.All(list.Earlier, update => Assert.Null(update.Author));
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.False(await db.People.AnyAsync(person => person.Name == "Omar Said", Ct));
        Assert.Equal([(ImportReportKind.StatusUpdateCommentsLeftOut, string.Empty, null, null), (ImportReportKind.StatusUpdateAuthorDropped, "Spring release", "Omar Said", null)], await LossesAsync());
    }

    [Fact]
    public async Task An_update_too_long_for_Hasana_is_cut_and_listed_and_one_with_no_title_takes_its_day()
    {
        string title = new('t', 201);
        string text = new('x', 100_001);
        Post($$"""{"title":"{{title}}","status_type":"on_track","text":"{{text}}","created_at":"{{Day(1)}}",{{LINA}}}""",
            $$"""{"title":" ","status_type":"on_track","text":"Said","created_at":"{{Day(2)}}",{{LINA}}}""");

        await ImportAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        List<StatusUpdate> updates = await db.StatusUpdates.OrderBy(update => update.PostedAt).ToListAsync(Ct);
        Assert.Equal((200, 100_000), (updates[0].Title.Length, updates[0].CurrentProgress.Length));
        Assert.Equal("2 Mar 2025", updates[1].Title);
        Assert.Equal([(ImportReportKind.StatusUpdateCommentsLeftOut, string.Empty, null, null), (ImportReportKind.StatusUpdateShortened, "Spring release", title, new DateOnly(2025, 3, 1))], await LossesAsync());
    }

    [Fact]
    public async Task A_project_that_posted_in_Asana_owes_its_first_update_at_the_end_of_the_first_full_two_weeks()
    {
        long project = await ImportAsync();

        Assert.Equal(StatusCadence.EveryTwoWeeks, (await Updates.GetCadenceAsync(project, Ct)).Cadence);
        await CheckOnAsync(FIRST_DUE.AddDays(-1));
        Assert.False((await Updates.GetStatusUpdatesAsync(project, Ct)).IsStatusLate);
        Assert.Equal((0, 0), (await _workspace.ToldAsync(_lead, NoticeKind.StatusUpdateDue), await _workspace.ToldAsync(_lead, NoticeKind.OwedStatusLate)));

        await CheckOnAsync(FIRST_DUE);
        Assert.Equal((1, 0), (await _workspace.ToldAsync(_lead, NoticeKind.StatusUpdateDue), await _workspace.ToldAsync(_lead, NoticeKind.OwedStatusLate)));

        await CheckOnAsync(FIRST_DUE.AddDays(4));
        Assert.True((await Updates.GetStatusUpdatesAsync(project, Ct)).IsStatusLate);
        Assert.Equal((0, 1), (await _workspace.ToldAsync(_lead, NoticeKind.StatusUpdateDue), await _workspace.ToldAsync(_lead, NoticeKind.OwedStatusLate)));
    }

    [Fact]
    public async Task A_project_whose_last_Asana_update_put_it_on_hold_owes_none()
    {
        Post($$"""{"title":"Paused","status_type":"on_hold","text":"","created_at":"{{Day(1)}}",{{LINA}}}""");
        await ImportAsync();

        await CheckOnAsync(FIRST_DUE);

        Assert.Equal(0, await _workspace.ToldAsync(_lead, NoticeKind.StatusUpdateDue));
    }

    [Fact]
    public async Task An_open_project_whose_last_Asana_update_was_Complete_has_no_status_and_owes_none_until_it_posts_again()
    {
        Post($$"""{"title":"Done","status_type":"complete","text":"","created_at":"{{Day(1)}}",{{LINA}}}""");
        long project = await ImportAsync();
        ProjectSummary listed = (await _workspace.Server.Api<IProjectService>(_lead.Browser).GetProjectsAsync(Ct)).Single(item => item.Id == project);
        Assert.Equal((false, null, true), (listed.IsCompleted, listed.Status.Value, listed.Status.HasNoneSinceReopening));

        await CheckOnAsync(FIRST_DUE);
        Assert.Equal(0, await _workspace.ToldAsync(_lead, NoticeKind.StatusUpdateDue));
        await CheckOnAsync(FIRST_DUE.AddDays(4));
        Assert.Equal((false, 0), ((await Updates.GetStatusUpdatesAsync(project, Ct)).IsStatusLate, await _workspace.ToldAsync(_lead, NoticeKind.OwedStatusLate)));

        await PostInHasanaAsync(project, StatusUpdateValue.OnTrack);
        await CheckOnAsync(FIRST_DUE.AddDays(32));
        Assert.Equal((true, 1), ((await Updates.GetStatusUpdatesAsync(project, Ct)).IsStatusLate, await _workspace.ToldAsync(_lead, NoticeKind.OwedStatusLate)));
    }

    [Fact]
    public async Task A_project_completed_in_Asana_with_a_Complete_update_owes_updates_once_it_is_reopened()
    {
        Post($$"""{"title":"Done","status_type":"complete","text":"","created_at":"{{Day(1)}}",{{LINA}}}""");
        long project = await ImportCompletedAsync();

        await _workspace.Server.Api<IProjectService>(_lead.Browser).SetCompletedAsync(new ProjectCompletionForm { ProjectId = project, IsCompleted = false }, Ct);

        await CheckOnAsync(FIRST_DUE);
        Assert.Equal(1, await _workspace.ToldAsync(_lead, NoticeKind.StatusUpdateDue));
        await CheckOnAsync(FIRST_DUE.AddDays(4));
        Assert.True((await Updates.GetStatusUpdatesAsync(project, Ct)).IsStatusLate);
    }

    [Fact]
    public async Task A_project_that_never_posted_starts_with_its_cadence_off_and_an_empty_report()
    {
        Post();

        long project = await ImportAsync();

        Assert.Equal(StatusCadence.Off, (await Updates.GetCadenceAsync(project, Ct)).Cadence);
        Assert.Empty(await LossesAsync());
    }

    [Fact]
    public async Task An_imported_update_tells_nobody_is_in_no_activity_and_shows_wherever_the_status_shows()
    {
        long project = await ImportAsync();

        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
        {
            Assert.False(await db.InboxItems.AnyAsync(item => item.ProjectId == project, Ct));
            Assert.False(await db.ProjectActivities.AnyAsync(Ct));
        }

        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_lead.Browser, AgentAccess.ReadOnly)).AccessToken);
        AgentProject read = await agent.ReadAsync<AgentProject>("get_project", new { projectId = project });
        Assert.Equal(("Week 12", true, null, null), (read.LatestStatusUpdate!.Summary.Title, read.LatestStatusUpdate.Summary.IsImported, read.LatestStatusUpdate.Summary.Author, read.LatestStatusUpdate.Progress));
        ProjectOverview overview = await _workspace.Server.Api<IProjectOverviewService>(_lead.Browser).GetOverviewAsync(project, Ct);
        Assert.Equal(StatusUpdateValue.AtRisk, overview.Headline!.Status.Value);
    }

    [Fact]
    public async Task A_comment_on_an_update_by_a_Former_Asana_user_tells_nobody_and_one_by_a_person_tells_them()
    {
        TestWorkspace.Member member = await _workspace.AddPersonToAsync("Sami Nasser", (await TeamIdAsync(), TeamRole.Member));
        StatusUpdateList list = await Updates.GetStatusUpdatesAsync(await ImportAsync(), Ct);
        IStatusUpdateCommentService comments = _workspace.Server.Api<IStatusUpdateCommentService>(member.Browser);

        await comments.AddCommentAsync(new NewStatusUpdateCommentForm { StatusUpdateId = list.Latest!.Summary.Id, Body = "Still late?" }, Ct);
        Assert.Equal(0, await _workspace.ToldAsync(_lead, NoticeKind.CommentedOnStatusUpdate));

        await comments.AddCommentAsync(new NewStatusUpdateCommentForm { StatusUpdateId = Assert.Single(list.Earlier).Id, Body = "Good week" }, Ct);
        Assert.Equal(1, await _workspace.ToldAsync(_lead, NoticeKind.CommentedOnStatusUpdate));
    }

    [Fact]
    public async Task Editing_or_deleting_an_update_of_a_project_completed_in_Asana_without_a_Complete_one_keeps_it_completed()
    {
        long project = await ImportCompletedAsync();
        StatusUpdateList list = await Updates.GetStatusUpdatesAsync(project, Ct);
        StatusUpdateView latest = list.Latest!;

        await Updates.EditAsync(new StatusUpdateEditForm { StatusUpdateId = latest.Summary.Id, Value = StatusUpdateValue.AtRisk, Title = "Week twelve", Previous = StatusUpdateContent<StatusUpdateValue>.Of(latest) }, Ct);
        await Updates.DeleteAsync(Assert.Single(list.Earlier).Id, Ct);

        await AssertCompletedInAsanaAsync();
        StatusUpdateView edited = (await Updates.GetStatusUpdatesAsync(project, Ct)).Latest!;
        Assert.Equal(("Week twelve", true, true, At(20)), (edited.Summary.Title, edited.Summary.IsEdited, edited.Summary.IsImported, edited.Summary.PostedAt));
        Assert.Null(edited.Progress);
    }

    [Fact]
    public async Task A_project_completed_in_Asana_stays_completed_when_its_latest_update_is_made_Complete_and_back()
    {
        long project = await ImportCompletedAsync();

        await ChangeLatestAsync(project, StatusUpdateValue.Complete);
        await ChangeLatestAsync(project, StatusUpdateValue.AtRisk);

        await AssertCompletedInAsanaAsync();
    }

    [Fact]
    public async Task A_project_completed_in_Asana_stays_completed_when_a_Complete_update_posted_in_Hasana_is_deleted()
    {
        long project = await ImportCompletedAsync();

        await Updates.DeleteAsync(await PostInHasanaAsync(project, StatusUpdateValue.Complete), Ct);

        await AssertCompletedInAsanaAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_project_completed_in_Asana_stays_completed_when_its_imported_Complete_update_is_edited_or_deleted(bool isDeleted)
    {
        Post($$"""{"title":"Done","status_type":"complete","text":"","created_at":"{{Day(1)}}",{{LINA}}}""");
        long project = await ImportCompletedAsync();

        if (isDeleted)
            await Updates.DeleteAsync((await Updates.GetStatusUpdatesAsync(project, Ct)).Latest!.Summary.Id, Ct);
        else
            await ChangeLatestAsync(project, StatusUpdateValue.OffTrack);

        await AssertCompletedInAsanaAsync();
    }

    [Fact]
    public async Task A_load_broken_off_and_run_again_brings_each_update_once_and_removing_the_trial_takes_them_all_away()
    {
        await _crawl.CrawlAsync();
        long asanaProject = (await _crawl.Import.GetAsync(Ct)).Projects.Single().Id;
        await _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Trial, ProjectIds = [asanaProject] }, Ct);
        await _crawl.UntilLoadedAsync();
        ImportSlice slice;
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
        {
            await db.ImportReportEntries.Where(entry => entry.Kind == ImportReportKind.StatusUpdateCommentsLeftOut).ExecuteDeleteAsync(Ct);
            await db.ImportLoads.ExecuteUpdateAsync(set => set.SetProperty(load => load.State, ImportLoadState.Running), Ct);
            await db.ImportLoadProjects.ExecuteUpdateAsync(set => set.SetProperty(project => project.IsDone, false), Ct);
            slice = await db.ImportLoads.Select(load => new ImportSlice(load.Id, load.Slice)).SingleAsync(Ct);
        }

        await using (AsyncServiceScope scope = _workspace.Server.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IJobHandler<ImportSlice>>().HandleAsync(slice, Ct);

        await _crawl.UntilLoadedAsync();
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            Assert.Equal(["Week 11", "Week 12"], await db.StatusUpdates.OrderBy(update => update.PostedAt).Select(update => update.Title).ToListAsync(Ct));

        Assert.Equal([(ImportReportKind.StatusUpdateCommentsLeftOut, string.Empty, null, null), (ImportReportKind.StatusUpdateAuthorDropped, "Spring release", "Omar Said", null)], await LossesAsync());
        long latest = (await Updates.GetStatusUpdatesAsync(await ProjectIdAsync(), Ct)).Latest!.Summary.Id;
        await _workspace.Server.Api<IStatusUpdateCommentService>(_lead.Browser).AddCommentAsync(new NewStatusUpdateCommentForm { StatusUpdateId = latest, Body = "Noted" }, Ct);

        await _crawl.Load.RemoveTrialAsync(Ct);

        await using HasanaDbContext left = _workspace.Server.OpenDatabase();
        Assert.Equal((0, 0, 0), (await left.StatusUpdates.CountAsync(Ct), await left.StatusUpdateComments.CountAsync(Ct), await left.ImportReportEntries.CountAsync(Ct)));
    }

    [Fact]
    public async Task The_report_says_once_for_the_whole_load_that_comments_on_status_updates_are_left_out()
    {
        _crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "Art"));
        _crawl.Asana.Changed["projects/1002/tasks"] = """{"data":[]}""";
        Post($$"""{"title":"Week 1","status_type":"on_track","text":"","created_at":"{{Day(1)}}",{{LINA}}}""");
        _crawl.Asana.Changed["status_updates/1002"] = _crawl.Asana.Changed[UPDATES];

        await _crawl.CrawlAsync();
        await _crawl.LoadEverythingAsync();

        Assert.Equal([(ImportReportKind.StatusUpdateCommentsLeftOut, string.Empty, null, null)], await LossesAsync());
    }

    private async Task CheckOnAsync(DateOnly day)
    {
        _workspace.Server.Clock.Advance(new DateTimeOffset(day, new TimeOnly(12, 0), TimeSpan.Zero) - _workspace.Server.Clock.GetUtcNow());
        await _workspace.Server.RunCheckAsync<StatusCadenceWorker>();
    }

    private static DateTimeOffset At(int day) => new(2025, 3, day, 9, 0, 0, TimeSpan.Zero);

    private static string Day(int day) => $"2025-03-{day:00}T09:00:00.000Z";

    private void Post(params string[] updates) => _crawl.Asana.Changed[UPDATES] = $$"""{"data":[{{string.Join(',', updates)}}],"next_page":null}""";

    private async Task<long> ImportAsync()
    {
        await _crawl.CrawlAsync();
        await _crawl.LoadEverythingAsync();
        return await ProjectIdAsync();
    }

    /// <summary>Imports the project as one completed in Asana.</summary>
    private Task<long> ImportCompletedAsync()
    {
        _crawl.Describe("1001", """{"completed":true,"completed_at":"2025-04-01T10:00:00.000Z"}""");
        return ImportAsync();
    }

    private async Task AssertCompletedInAsanaAsync()
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(new DateTimeOffset(2025, 4, 1, 10, 0, 0, TimeSpan.Zero), (await db.Projects.SingleAsync(Ct)).CompletedAt);
    }

    private Task<long> PostInHasanaAsync(long project, StatusUpdateValue value) =>
        Updates.PostAsync(new NewStatusUpdateForm { ProjectId = project, Value = value, Title = "Posted here" }, Ct);

    private async Task ChangeLatestAsync(long project, StatusUpdateValue value)
    {
        StatusUpdateView latest = (await Updates.GetStatusUpdatesAsync(project, Ct)).Latest!;
        await Updates.EditAsync(new StatusUpdateEditForm { StatusUpdateId = latest.Summary.Id, Value = value, Title = latest.Summary.Title, CurrentProgress = latest.CurrentProgress, NextSteps = latest.NextSteps, Previous = StatusUpdateContent<StatusUpdateValue>.Of(latest) }, Ct);
    }

    private async Task<long> ProjectIdAsync()
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.Projects.Select(project => project.Id).SingleAsync(Ct);
    }

    private async Task<long> TeamIdAsync()
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.Teams.Where(team => team.Name == "Art").Select(team => team.Id).SingleAsync(Ct);
    }

    private async Task<IEnumerable<(ImportReportKind Kind, string SourceName, string? Subject, DateOnly? Date)>> LossesAsync() =>
        (await _crawl.LossesAsync()).Select(entry => (entry.Kind, entry.SourceName, entry.Subject, entry.Date));
}
