using Hasana.Application.Activity;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class ProjectOverviewTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _guest = null!;
    private TestWorkspace.Member _omar = null!;
    private IProjectOverviewService _overviews = null!;
    private long _art;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _lina = await _workspace.AddPersonToAsync("Lina Farouk", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _guest = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Guest));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _overviews = Overviews(_mona);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Whoever_works_on_the_team_describes_the_project_and_every_reader_reads_it()
    {
        await DescribeAsync(_mona, "We ship **spring** on time.");

        ProjectOverview asMember = await _overviews.GetOverviewAsync(_project, Ct);
        ProjectOverview asGuest = await Overviews(_guest).GetOverviewAsync(_project, Ct);

        Assert.Equal((true, "We ship **spring** on time."), (asMember.CanEdit, asMember.Description));
        Assert.Contains("<strong>spring</strong>", asMember.DescriptionHtml);
        Assert.Equal((false, string.Empty), (asGuest.CanEdit, asGuest.Description));
        Assert.Equal(asMember.DescriptionHtml, asGuest.DescriptionHtml);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Overviews(_guest).DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = _project, Description = "Mine" }, Ct));
    }

    [Fact]
    public async Task Who_may_not_change_the_project_is_refused_before_the_text_is_read()
    {
        ProjectDescriptionForm form = new() { ProjectId = _project, Description = new string('a', TaskItem.MAX_DESCRIPTION_LENGTH + 1) };

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Overviews(_guest).DescribeProjectAsync(form, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionTooLong, () => Overviews(_mona).DescribeProjectAsync(form, Ct));
    }

    [Fact]
    public async Task The_last_of_two_descriptions_wins_and_both_are_kept()
    {
        await DescribeAsync(_mona, "First");

        await DescribeAsync(_lina, "Lina's");

        ProjectOverview overview = await _overviews.GetOverviewAsync(_project, Ct);
        Assert.Equal(("Lina's", 2, 2), (overview.Description, overview.DescriptionVersion, overview.Activity.Count(entry => entry.Kind == ProjectActivityKind.DescriptionChanged)));
    }

    [Fact]
    public async Task A_description_change_is_kept_with_its_changes_and_a_later_one_by_the_same_person_in_five_minutes_folds_into_it()
    {
        await DescribeAsync(_mona, "One");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(2));
        await DescribeAsync(_mona, "One two");

        ProjectActivityView folded = Assert.Single((await _overviews.GetOverviewAsync(_project, Ct)).Activity, entry => entry.Kind == ProjectActivityKind.DescriptionChanged);
        DescriptionDiff diff = await _overviews.GetDescriptionChangesAsync(_project, folded.RevisionId!.Value, Ct);

        Assert.Equal("Mona Al-Saud", folded.Actor.Name);
        Assert.True(diff.HasChanges());
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(6));
        await DescribeAsync(_mona, "One two three");
        await DescribeAsync(_lina, "Lina rewrote it");
        Assert.Equal(["Lina Farouk", "Mona Al-Saud", "Mona Al-Saud"], (await _overviews.GetOverviewAsync(_project, Ct)).Activity.Where(entry => entry.Kind == ProjectActivityKind.DescriptionChanged).Select(entry => entry.Actor.Name));
    }

    [Fact]
    public async Task A_change_that_comes_back_to_where_the_entry_started_removes_the_entry()
    {
        await DescribeAsync(_mona, "One");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(10));
        await DescribeAsync(_mona, "One two");
        await DescribeAsync(_mona, "One");

        IReadOnlyList<ProjectActivityView> left = (await _overviews.GetOverviewAsync(_project, Ct)).Activity;

        Assert.Equal([ProjectActivityKind.DescriptionChanged, ProjectActivityKind.Made], left.Select(entry => entry.Kind));
    }

    [Fact]
    public async Task A_revision_of_another_project_is_not_found_and_an_outsider_reads_nothing_of_a_private_project()
    {
        await DescribeAsync(_mona, "Open");
        long revision = (await _overviews.GetOverviewAsync(_project, Ct)).Activity.Single(entry => entry.Kind == ProjectActivityKind.DescriptionChanged).RevisionId!.Value;
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDescriptionChange, () => _overviews.GetDescriptionChangesAsync(secret, revision, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Overviews(_omar).GetOverviewAsync(secret, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Overviews(_omar).GetActivityAsync(secret, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Overviews(_omar).GetDescriptionChangesAsync(secret, revision, Ct));
    }

    [Fact]
    public async Task Whoever_a_description_newly_mentions_is_told_once_and_the_one_who_wrote_it_is_not()
    {
        IInboxService omarInbox = _workspace.Server.Api<IInboxService>(_omar.Browser);
        string mention = $"Ask [@x](hasana:person/{_omar.Id}) and [@y](hasana:person/{_mona.Id})";

        await DescribeAsync(_mona, mention);
        await DescribeAsync(_mona, mention + " today");

        InboxItemView told = Assert.Single(await omarInbox.GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal((NoticeKind.MentionedInProject, _project), (told.Kind, told.ProjectId));
        Assert.Null(told.TaskId);
        Assert.Contains("Spring release", told.Text);
        Assert.Empty(await _workspace.Server.Api<IInboxService>(_mona.Browser).GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task A_description_mentioning_a_team_tells_its_lead_the_way_a_task_description_does()
    {
        await DescribeAsync(_mona, $"[Art](hasana:team/{_art})");
        await DescribeAsync(_mona, $"[Art](hasana:team/{_art}) again");

        InboxItemView told = Assert.Single(await _workspace.Server.Api<IInboxService>(_lina.Browser).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal((NoticeKind.MentionedYourTeamInProject, _project), (told.Kind, told.ProjectId));
        Assert.Empty(await _workspace.Server.Api<IInboxService>(_omar.Browser).GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task A_mention_of_a_person_who_may_not_read_the_project_tells_them_nothing_they_can_see()
    {
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));

        await Overviews(_mona).DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = secret, Description = $"Ask [@x](hasana:person/{_omar.Id})" }, Ct);

        Assert.Empty(await _workspace.Server.Api<IInboxService>(_omar.Browser).GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task A_header_only_read_names_the_project_and_lists_no_tasks()
    {
        await _mona.QuickAddAsync(_project, "Ink the hero");

        ProjectDetail full = await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct);
        ProjectDetail header = await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project, IsHeaderOnly = true }, Ct);

        Assert.Equal(["Ink the hero"], full.Sections.SelectMany(section => section.Tasks).Select(task => task.Name));
        Assert.Empty(header.Sections);
        Assert.Equal((full.Name, full.TeamName, full.Visibility, full.CanEdit), (header.Name, header.TeamName, header.Visibility, header.CanEdit));
    }

    [Fact]
    public async Task Visibility_and_review_rule_changes_are_recorded_and_a_change_to_nothing_is_not()
    {
        await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _project, Visibility = ItemVisibility.Public }, Ct);
        await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _project, Visibility = ItemVisibility.Private }, Ct);
        await _lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project }, Ct);
        await _lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, ShouldCompleteOnApproval = false, RequiredReviewerIds = [_mona.Id] }, Ct);

        IReadOnlyList<ProjectActivityView> activity = (await _overviews.GetOverviewAsync(_project, Ct)).Activity;

        Assert.Equal([ProjectActivityKind.ReviewRulesChanged, ProjectActivityKind.VisibilityChanged, ProjectActivityKind.Made], activity.Select(entry => entry.Kind));
        Assert.Equal((ItemVisibility.Public, ItemVisibility.Private), (activity[1].FromVisibility, activity[1].ToVisibility));
        Assert.Equal("Lina Farouk", activity[0].Actor.Name);
    }

    [Fact]
    public async Task The_overview_shows_the_latest_ten_entries_and_says_when_there_are_more_and_all_of_them_come_newest_first()
    {
        for (int index = 0; index < 12; index++)
        {
            await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _project, Visibility = index % 2 == 0 ? ItemVisibility.Private : ItemVisibility.Public }, Ct);
            _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        ProjectOverview overview = await _overviews.GetOverviewAsync(_project, Ct);
        IReadOnlyList<ProjectActivityView> all = await _overviews.GetActivityAsync(_project, Ct);

        Assert.Equal((10, true, 13), (overview.Activity.Count, overview.HasMoreActivity, all.Count));
        Assert.Equal(all.Take(10).Select(entry => entry.At), overview.Activity.Select(entry => entry.At));
        Assert.Equal(all.OrderByDescending(entry => entry.At).Select(entry => entry.At), all.Select(entry => entry.At));
    }

    [Fact]
    public async Task The_activity_comes_in_pages_of_twenty_that_together_hold_every_entry_once_newest_first()
    {
        for (int index = 0; index < 40; index++)
        {
            await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _project, Visibility = index % 2 == 0 ? ItemVisibility.Private : ItemVisibility.Public }, Ct);
            if (index is 10 or 30)
                _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        ActivityPage<ProjectActivityView> first = await _overviews.GetActivityAsync(new ProjectActivityQuery { ProjectId = _project }, Ct);
        ActivityPage<ProjectActivityView> second = await _overviews.GetActivityAsync(EarlierThan(first.Items[^1]), Ct);
        ActivityPage<ProjectActivityView> last = await _overviews.GetActivityAsync(EarlierThan(second.Items[^1]), Ct);

        Assert.Equal([(20, true), (20, true), (1, false)], new[] { first, second, last }.Select(page => (page.Items.Count, page.HasMore)));
        ProjectActivityView[] all = [.. first.Items, .. second.Items, .. last.Items];
        Assert.Equal(41, all.Select(entry => entry.Id).Distinct().Count());
        Assert.Equal(all.OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id), all);
        Assert.Equal(ProjectActivityKind.Made, all[^1].Kind);
    }

    [Fact]
    public async Task A_page_that_ends_with_the_earliest_entry_has_no_more()
    {
        for (int index = 0; index < 19; index++)
            await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _project, Visibility = index % 2 == 0 ? ItemVisibility.Private : ItemVisibility.Public }, Ct);

        ActivityPage<ProjectActivityView> page = await _overviews.GetActivityAsync(new ProjectActivityQuery { ProjectId = _project }, Ct);

        Assert.Equal((20, false), (page.Items.Count, page.HasMore));
    }

    [Fact]
    public async Task A_place_written_in_another_time_zone_reads_the_same_page()
    {
        await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _project, Visibility = ItemVisibility.Private }, Ct);
        ProjectActivityView latest = (await _overviews.GetOverviewAsync(_project, Ct)).Activity[0];

        ActivityPage<ProjectActivityView> page = await _overviews.GetActivityAsync(EarlierThan(latest with { At = latest.At.ToOffset(TimeSpan.FromHours(3)) }), Ct);

        Assert.Equal(ProjectActivityKind.Made, Assert.Single(page.Items).Kind);
    }

    [Fact]
    public async Task A_project_with_ten_entries_or_fewer_has_no_more()
    {
        await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _project, Visibility = ItemVisibility.Private }, Ct);

        Assert.False((await _overviews.GetOverviewAsync(_project, Ct)).HasMoreActivity);
    }

    [Fact]
    public async Task Project_members_show_for_a_Private_project_only()
    {
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        await _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = secret, PersonId = _omar.Id }, Ct);

        Assert.Null((await _overviews.GetOverviewAsync(_project, Ct)).Members);
        Assert.Equal(["Omar Haddad"], (await Overviews(_omar).GetOverviewAsync(secret, Ct)).Members!.Select(member => member.Name));
    }

    [Fact]
    public async Task The_counts_cover_the_open_tasks_waiting_in_Intake_in_review_and_awaiting_a_decision()
    {
        long air = await _workspace.CreateTeamAsync("Air");
        long waiting = await _mona.QuickAddAsync(_project, "Needs triage");
        long closedWaiting = await _mona.QuickAddAsync(_project, "Closed in Intake");
        long reviewed = await _mona.QuickAddAsync(_project, "Reviewed");
        long changes = await _mona.QuickAddAsync(_project, "Changes asked");
        long deciding = await _mona.QuickAddAsync(_project, "Deciding");
        long closedReviewed = await _mona.QuickAddAsync(_project, "Approved");
        await _mona.QuickAddAsync(_project, "Plain");
        await _mona.AssignTeamAsync(waiting, air);
        await _mona.AssignTeamAsync(closedWaiting, air);
        await SetStatusAsync(reviewed, WorkStatus.InReview);
        await SetStatusAsync(changes, WorkStatus.ChangesRequested);
        await SetStatusAsync(deciding, WorkStatus.AwaitingDecision);
        await SetStatusAsync(closedReviewed, WorkStatus.Approved);
        await SetStatusAsync(closedWaiting, WorkStatus.Done);

        OverviewCounts counts = (await _overviews.GetOverviewAsync(_project, Ct)).Counts;

        Assert.Equal(new OverviewCounts(1, 2, 1, 0), counts);
    }

    [Fact]
    public async Task The_late_count_covers_open_tasks_past_their_Due_date()
    {
        long late = await _mona.QuickAddAsync(_project, "Late");
        long lateButDone = await _mona.QuickAddAsync(_project, "Late but done");
        long upcoming = await _mona.QuickAddAsync(_project, "Upcoming");
        await _mona.QuickAddAsync(_project, "Undated");
        await SetDueAsync(late, new DateOnly(2000, 1, 2));
        await SetDueAsync(lateButDone, new DateOnly(2000, 1, 2));
        await SetDueAsync(upcoming, new DateOnly(2100, 1, 3));
        await SetStatusAsync(lateButDone, WorkStatus.Done);

        Assert.Equal(new OverviewCounts(0, 0, 0, 1), (await _overviews.GetOverviewAsync(_project, Ct)).Counts);
    }

    [Fact]
    public async Task The_callers_own_open_tasks_are_counted_for_them_alone()
    {
        await _mona.QuickAddOwnAsync(_project, "Mine");
        await SetStatusAsync(await _mona.QuickAddOwnAsync(_project, "Mine but done"), WorkStatus.Done);
        await _mona.QuickAddAsync(_project, "Nobody's");

        Assert.Equal(1, (await _overviews.GetOverviewAsync(_project, Ct)).Counts.Mine);
        Assert.Equal(0, (await Overviews(_omar).GetOverviewAsync(_project, Ct)).Counts.Mine);
    }

    [Fact]
    public async Task A_task_that_only_another_project_lists_is_not_counted()
    {
        long air = await _workspace.CreateTeamAsync("Air");
        long other = await _mona.CreateProjectAsync("Other", _art);
        long task = await _mona.QuickAddAsync(other, "Elsewhere");
        await _mona.AssignTeamAsync(task, air);

        Assert.Equal(new OverviewCounts(0, 0, 0, 0), (await _overviews.GetOverviewAsync(_project, Ct)).Counts);
    }

    [Fact]
    public async Task A_description_change_reaches_a_browser_watching_the_project()
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);

        await DescribeAsync(_mona, "Live");

        await signal.WaitAsync();
    }

    private IProjectOverviewService Overviews(TestWorkspace.Member person) => _workspace.Server.Api<IProjectOverviewService>(person.Browser);

    private ProjectActivityQuery EarlierThan(ProjectActivityView entry) => new() { ProjectId = _project, Before = new ProjectActivityPlace(entry.At, entry.Id) };

    private Task DescribeAsync(TestWorkspace.Member person, string description) =>
        Overviews(person).DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = _project, Description = description, IsLeaving = true }, Ct);

    private async Task SetDueAsync(long taskId, DateOnly due)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Tasks.Where(task => task.Id == taskId).ExecuteUpdateAsync(setters => setters.SetProperty(task => task.DueDate, due), Ct);
    }

    private async Task SetStatusAsync(long taskId, WorkStatus status)
    {
        DateTimeOffset? closedAt = status.IsClosed() ? DateTimeOffset.UnixEpoch : null;
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Tasks.Where(task => task.Id == taskId).ExecuteUpdateAsync(setters => setters.SetProperty(task => task.Status, status).SetProperty(task => task.ClosedAt, closedAt), Ct);
    }
}
