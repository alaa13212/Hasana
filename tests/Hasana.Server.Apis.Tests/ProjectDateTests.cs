using System.Net;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

public sealed class ProjectDateTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const char ISOLATE_START = '\u2068';
    private const char ISOLATE_END = '\u2069';
    private const int RACES = 3;
    private static readonly DateOnly TODAY = new(2027, 3, 10);
    private static readonly DateOnly START = new(2027, 3, 1);
    private static readonly DateOnly FINISH = new(2027, 3, 20);
    private static readonly DateOnly MOVED_FINISH = new(2027, 4, 5);
    private static readonly TimeSpan HELD = TimeSpan.FromSeconds(1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _guest = null!;

    /// <summary>Lina leads Studio, above Art; Sami leads Art, Dina dispatches it, Mona and Huda work in it and Mona owns the project; the guest and Omar do not work on it.</summary>
    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres, TODAY);
        _huda = await _cast.Workspace.AddPersonToAsync("Huda Karim", (_cast.ArtId, TeamRole.Member));
        _guest = await _cast.Workspace.AddPersonToAsync("Rami Guest", (_cast.ArtId, TeamRole.Guest));
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_new_Delivery_project_has_no_dates_and_anyone_who_works_on_the_team_s_projects_sets_and_changes_both()
    {
        Assert.Equal(ProjectDates.None, await DatesAsync(_cast.Omar));

        await SetAsync(_huda, (START, FINISH));
        Assert.Equal(new ProjectDates(START, FINISH, FINISH, IsLate: false), await DatesAsync(_cast.Omar));

        await Projects(_cast.Sami).SetDatesAsync(new ProjectDatesForm { ProjectId = _cast.ProjectId, Start = new DateUpdate(null) }, Ct);
        Assert.Equal(new ProjectDates(null, FINISH, FINISH, IsLate: false), await DatesAsync(_cast.Omar));
    }

    [Fact]
    public async Task Those_who_do_not_work_on_the_team_s_projects_a_Backlog_and_a_start_after_the_Target_finish_are_refused()
    {
        long backlog = await _cast.Mona.CreateBacklogAsync("Chores", _cast.ArtId);
        await SetAsync(_cast.Mona, (START, FINISH));

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => SetAsync(_guest, (START, MOVED_FINISH)));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => SetAsync(_cast.Omar, (START, MOVED_FINISH)));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectDatesNeedDeliveryProject,
            () => Projects(_cast.Mona).SetDatesAsync(new ProjectDatesForm { ProjectId = backlog, TargetFinish = new DateUpdate(FINISH) }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectStartAfterTargetFinish, () => SetAsync(_cast.Mona, (FINISH.AddDays(1), FINISH)));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectStartAfterTargetFinish,
            () => Projects(_cast.Mona).SetDatesAsync(new ProjectDatesForm { ProjectId = _cast.ProjectId, TargetFinish = new DateUpdate(START.AddDays(-1)) }, Ct));

        Assert.Equal(new ProjectDates(START, FINISH, FINISH, IsLate: false), await DatesAsync(_cast.Omar));
    }

    [Fact]
    public async Task The_first_Target_finish_is_kept_beside_a_moved_one_and_through_a_clear()
    {
        await SetAsync(_cast.Mona, (START, FINISH));
        await SetTargetFinishAsync(_cast.Mona, MOVED_FINISH);

        ProjectDates moved = await DatesAsync(_cast.Omar);
        Assert.Equal((FINISH, MOVED_FINISH, true), (moved.FirstTargetFinish, moved.TargetFinish, moved.IsMoved));

        await SetTargetFinishAsync(_cast.Mona, null);
        ProjectDates cleared = await DatesAsync(_cast.Omar);
        Assert.Equal((FINISH, null, false), (cleared.FirstTargetFinish, cleared.TargetFinish, cleared.IsMoved));

        await SetTargetFinishAsync(_cast.Mona, MOVED_FINISH.AddDays(7));
        Assert.Equal(new ProjectDates(START, MOVED_FINISH.AddDays(7), FINISH, IsLate: false), await DatesAsync(_cast.Omar));
        Assert.True((await DatesAsync(_cast.Omar)).IsMoved);

        await SetTargetFinishAsync(_cast.Mona, FINISH);
        Assert.False((await DatesAsync(_cast.Omar)).IsMoved);
    }

    [Fact]
    public async Task Each_date_move_is_in_the_Project_activity_with_who_and_both_dates()
    {
        await SetAsync(_cast.Mona, (START, FINISH));
        await SetAsync(_cast.Mona, (START, FINISH));
        await SetTargetFinishAsync(_huda, MOVED_FINISH);
        await Projects(_huda).SetDatesAsync(new ProjectDatesForm { ProjectId = _cast.ProjectId, Start = new DateUpdate(null) }, Ct);

        IReadOnlyList<ProjectActivityView> entries = await _cast.Workspace.Server.Api<IProjectOverviewService>(BrowserOf(_cast.Omar)).GetActivityAsync(_cast.ProjectId, Ct);
        Assert.Equal(
        [
            (ProjectActivityKind.StartDateMoved, _huda.Id, (DateOnly?)START, (DateOnly?)null),
            (ProjectActivityKind.TargetFinishMoved, _huda.Id, FINISH, MOVED_FINISH),
            (ProjectActivityKind.TargetFinishMoved, _cast.Mona.Id, null, FINISH),
            (ProjectActivityKind.StartDateMoved, _cast.Mona.Id, null, START),
        ], entries.Where(IsDateMove).Select(entry => (entry.Kind, entry.Actor.Id, entry.FromDate, entry.ToDate)));
    }

    [Fact]
    public async Task An_open_Delivery_project_past_its_Target_finish_is_late_in_its_header_the_project_lists_and_Search_archived_too_until_completed()
    {
        await SetAsync(_cast.Mona, (START, FINISH));
        Assert.False((await DatesAsync(_cast.Omar)).IsLate);
        Assert.False(await IsListedLateAsync(_cast.Omar));

        _cast.MoveTo(FINISH);
        Assert.False((await DatesAsync(_cast.Omar)).IsLate);

        _cast.MoveTo(FINISH.AddDays(1));
        Assert.True((await DatesAsync(_cast.Omar)).IsLate);
        Assert.True(await IsListedLateAsync(_cast.Omar));
        Assert.True((await Projects(_cast.Omar).GetActiveProjectsAsync(Ct)).Single(project => project.Id == _cast.ProjectId).IsLate);
        Assert.True(await IsFoundLateAsync(_cast.Omar));

        await Projects(_cast.Mona).SetArchivedAsync(new ProjectArchiveForm { ProjectId = _cast.ProjectId, IsArchived = true }, Ct);
        Assert.True((await DatesAsync(_cast.Omar)).IsLate);
        Assert.True(await IsListedLateAsync(_cast.Omar));
        await Projects(_cast.Mona).SetArchivedAsync(new ProjectArchiveForm { ProjectId = _cast.ProjectId, IsArchived = false }, Ct);

        await PostCompleteAsync();
        Assert.False((await DatesAsync(_cast.Omar)).IsLate);
        Assert.False(await IsListedLateAsync(_cast.Omar));
        Assert.False(await IsFoundLateAsync(_cast.Omar));
    }

    [Fact]
    public async Task An_archived_open_project_is_told_of_when_its_Target_finish_passes()
    {
        await SetAsync(_cast.Mona, (START, FINISH));
        await Projects(_cast.Mona).SetArchivedAsync(new ProjectArchiveForm { ProjectId = _cast.ProjectId, IsArchived = true }, Ct);

        await CheckOnAsync(FINISH.AddDays(1));

        Assert.Single(await PastTargetFinishNoticesAsync(_cast.Sami));
        Assert.Single(await PastTargetFinishNoticesAsync(_cast.Mona));
    }

    [Fact]
    public async Task The_Project_owner_and_the_owning_team_s_own_lead_are_told_once_when_the_Target_finish_passes_with_no_early_warning()
    {
        await SetAsync(_cast.Mona, (START, FINISH));
        await CheckOnAsync(FINISH);
        Assert.Empty(await PastTargetFinishNoticesAsync(_cast.Mona));

        await CheckOnAsync(FINISH.AddDays(1));
        await CheckOnAsync(FINISH.AddDays(2));

        foreach (TestWorkspace.Member told in new[] { _cast.Mona, _cast.Sami })
        {
            InboxItemView notice = Assert.Single(await PastTargetFinishNoticesAsync(told));
            Assert.Equal((_cast.ProjectId, $"The project {Isolated("Spring release")} passed its Target finish"), (notice.ProjectId, notice.Text));
        }

        await _cast.Workspace.Server.Api<IPersonLanguageService>(BrowserOf(_cast.Sami)).SaveAsync(Language.ARABIC, Ct);
        Assert.Equal($"تجاوز المشروع {Isolated("Spring release")} موعد الانتهاء المستهدف", Assert.Single(await PastTargetFinishNoticesAsync(_cast.Sami)).Text);
        foreach (TestWorkspace.Member untold in new[] { _cast.Lina, _cast.Dina, _huda })
            Assert.Empty(await PastTargetFinishNoticesAsync(untold));
    }

    [Fact]
    public async Task With_no_lead_of_its_own_the_owning_team_s_nearest_ancestor_lead_is_told_and_once_when_also_the_Project_owner()
    {
        await RemoveLeadAsync(_cast.Sami);
        await Projects(_cast.Mona).SetOwnerAsync(new ProjectOwnerForm { ProjectId = _cast.ProjectId, PersonId = _cast.Lina.Id }, Ct);
        await SetAsync(_cast.Mona, (START, FINISH));

        await CheckOnAsync(FINISH.AddDays(1));

        Assert.Single(await PastTargetFinishNoticesAsync(_cast.Lina));
        Assert.Empty(await PastTargetFinishNoticesAsync(_cast.Mona));
        Assert.Empty(await PastTargetFinishNoticesAsync(_cast.Sami));
    }

    [Fact]
    public async Task A_Target_finish_moved_later_is_told_again_when_the_new_one_passes_too()
    {
        await SetAsync(_cast.Mona, (START, FINISH));
        await CheckOnAsync(FINISH.AddDays(1));
        await SetTargetFinishAsync(_huda, MOVED_FINISH);
        Assert.False((await DatesAsync(_cast.Omar)).IsLate);
        await CheckOnAsync(MOVED_FINISH);

        Assert.Single(await PastTargetFinishNoticesAsync(_cast.Sami));

        await CheckOnAsync(MOVED_FINISH.AddDays(1));
        await CheckOnAsync(MOVED_FINISH.AddDays(2));

        Assert.Equal(2, (await PastTargetFinishNoticesAsync(_cast.Sami)).Count);
        Assert.Equal(2, (await PastTargetFinishNoticesAsync(_cast.Mona)).Count);
    }

    [Fact]
    public async Task A_Target_finish_set_to_a_date_already_passed_tells_at_once_all_but_whoever_set_it()
    {
        await SetTargetFinishAsync(_cast.Sami, TODAY.AddDays(-1));
        await CheckOnAsync(TODAY);

        Assert.Single(await PastTargetFinishNoticesAsync(_cast.Mona));
        Assert.Empty(await PastTargetFinishNoticesAsync(_cast.Sami));
        Assert.True((await DatesAsync(_cast.Omar)).IsLate);
    }

    [Fact]
    public async Task A_completed_project_is_not_told_of_and_reopening_it_past_its_Target_finish_tells_all_but_whoever_reopened_it()
    {
        await SetAsync(_cast.Mona, (START, FINISH));
        await CheckOnAsync(FINISH.AddDays(1));
        await PostCompleteAsync();
        await SetTargetFinishAsync(_cast.Mona, MOVED_FINISH);
        await CheckOnAsync(MOVED_FINISH.AddDays(1));

        Assert.Single(await PastTargetFinishNoticesAsync(_cast.Sami));

        await Projects(_cast.Mona).SetCompletedAsync(new ProjectCompletionForm { ProjectId = _cast.ProjectId, IsCompleted = false }, Ct);
        await CheckOnAsync(MOVED_FINISH.AddDays(2));

        Assert.Equal(2, (await PastTargetFinishNoticesAsync(_cast.Sami)).Count);
        Assert.Single(await PastTargetFinishNoticesAsync(_cast.Mona));
    }

    [Fact]
    public async Task A_completed_project_that_passed_its_Target_finish_while_open_is_told_of_again_on_reopening()
    {
        await SetAsync(_cast.Mona, (START, FINISH));
        await CheckOnAsync(FINISH.AddDays(1));
        await PostCompleteAsync();

        await Projects(_cast.Sami).SetCompletedAsync(new ProjectCompletionForm { ProjectId = _cast.ProjectId, IsCompleted = false }, Ct);

        Assert.Equal(2, (await PastTargetFinishNoticesAsync(_cast.Mona)).Count);
        Assert.Single(await PastTargetFinishNoticesAsync(_cast.Sami));
    }

    [Fact]
    public async Task Two_checks_at_once_tell_once()
    {
        await SetAsync(_cast.Mona, (START, FINISH));
        for (int race = 0; race < RACES; race++)
        {
            DateOnly finish = FINISH.AddDays(7 * race);
            await SetTargetFinishAsync(_huda, finish);
            _cast.MoveTo(finish.AddDays(1));

            await CheckWhileHeldAsync(checks: 2);

            Assert.Equal(race + 1, (await PastTargetFinishNoticesAsync(_cast.Sami)).Count);
        }
    }

    [Fact]
    public async Task Two_people_moving_the_Target_finish_at_once_each_record_the_date_they_moved_it_from()
    {
        await SetAsync(_cast.Mona, (START, FINISH));
        for (int race = 0; race < RACES; race++)
        {
            DateOnly monaFinish = MOVED_FINISH.AddDays(2 * race);
            DateOnly hudaFinish = monaFinish.AddDays(1);
            DateOnly? before = (await DatesAsync(_cast.Omar)).TargetFinish;

            await WhileHeldAsync(() => SetTargetFinishAsync(_cast.Mona, monaFinish), () => SetTargetFinishAsync(_huda, hudaFinish));

            IReadOnlyList<ProjectActivityView> moves = await _cast.Workspace.Server.Api<IProjectOverviewService>(BrowserOf(_cast.Omar)).GetActivityAsync(_cast.ProjectId, Ct);
            ProjectActivityView[] latest = moves.Where(entry => entry.Kind == ProjectActivityKind.TargetFinishMoved).Take(2).Reverse().ToArray();
            Assert.Equal(before, latest[0].FromDate);
            Assert.Equal(latest[0].ToDate, latest[1].FromDate);
            Assert.Equal(latest[1].ToDate, (await DatesAsync(_cast.Omar)).TargetFinish);
            Assert.Equal(new DateOnly?[] { monaFinish, hudaFinish }, latest.Select(entry => entry.ToDate).Order());
        }
    }

    [Fact]
    public async Task The_Target_finish_check_and_a_move_of_the_Target_finish_at_once_leave_the_moved_one_to_be_told_of_when_it_passes()
    {
        await SetAsync(_cast.Mona, (START, FINISH));
        for (int race = 0; race < RACES; race++)
        {
            DateOnly passed = (await DatesAsync(_cast.Omar)).TargetFinish!.Value;
            DateOnly moved = passed.AddDays(7);
            _cast.MoveTo(passed.AddDays(1));
            int toldBefore = (await PastTargetFinishNoticesAsync(_cast.Sami)).Count;

            await WhileHeldAsync(() => _cast.Workspace.Server.RunCheckAsync<PastTargetFinishWorker>(), () => SetTargetFinishAsync(_huda, moved));

            Assert.InRange((await PastTargetFinishNoticesAsync(_cast.Sami)).Count, toldBefore, toldBefore + 1);
            Assert.False((await DatesAsync(_cast.Omar)).IsLate);
            int toldAfterRace = (await PastTargetFinishNoticesAsync(_cast.Sami)).Count;

            await CheckOnAsync(moved.AddDays(1));
            Assert.Equal(toldAfterRace + 1, (await PastTargetFinishNoticesAsync(_cast.Sami)).Count);
        }
    }

    private static bool IsDateMove(ProjectActivityView entry) => entry.Kind is ProjectActivityKind.StartDateMoved or ProjectActivityKind.TargetFinishMoved;

    private static string Isolated(string name) => $"{ISOLATE_START}{name}{ISOLATE_END}";

    private Task SetAsync(TestWorkspace.Member member, (DateOnly? Start, DateOnly? TargetFinish) dates) =>
        Projects(member).SetDatesAsync(new ProjectDatesForm { ProjectId = _cast.ProjectId, Start = new DateUpdate(dates.Start), TargetFinish = new DateUpdate(dates.TargetFinish) }, Ct);

    private Task SetTargetFinishAsync(TestWorkspace.Member member, DateOnly? targetFinish) =>
        Projects(member).SetDatesAsync(new ProjectDatesForm { ProjectId = _cast.ProjectId, TargetFinish = new DateUpdate(targetFinish) }, Ct);

    private async Task<ProjectDates> DatesAsync(TestWorkspace.Member member) =>
        (await Projects(member).GetProjectAsync(new ProjectQuery { ProjectId = _cast.ProjectId, IsHeaderOnly = true }, Ct)).Dates;

    private async Task<bool> IsFoundLateAsync(TestWorkspace.Member member) =>
        (await _cast.Workspace.Server.Api<ISearchService>(BrowserOf(member)).SearchAsync(new SearchForm { Text = "Spring release" }, Ct)).Projects.Items.Single(project => project.Id == _cast.ProjectId).IsLate;

    private async Task<bool> IsListedLateAsync(TestWorkspace.Member member) => (await Projects(member).GetProjectsAsync(Ct)).Single(project => project.Id == _cast.ProjectId).IsLate;

    private Task<long> PostCompleteAsync() =>
        _cast.Workspace.Server.Api<IStatusUpdateService>(BrowserOf(_cast.Mona))
            .PostAsync(new NewStatusUpdateForm { ProjectId = _cast.ProjectId, Value = StatusUpdateValue.Complete, Title = "Done", CurrentProgress = "Shipped.", NextSteps = "None." }, Ct);

    private async Task RemoveLeadAsync(TestWorkspace.Member lead)
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await db.TeamMemberships.Where(membership => membership.PersonId == lead.Id).ExecuteUpdateAsync(set => set.SetProperty(membership => membership.Role, TeamRole.Member), Ct);
    }

    private async Task<IReadOnlyList<InboxItemView>> PastTargetFinishNoticesAsync(TestWorkspace.Member member) =>
        (await _cast.Workspace.Server.Api<IInboxService>(BrowserOf(member)).GetItemsAsync(InboxQueue.Activity, Ct)).Where(item => item.Kind == NoticeKind.PastTargetFinish).ToList();

    /// <summary>Moves the clock to nine in the morning of <paramref name="day" /> in Riyadh and runs one check of the Target finish job.</summary>
    private Task CheckOnAsync(DateOnly day)
    {
        _cast.MoveTo(day);
        return _cast.Workspace.Server.RunCheckAsync<PastTargetFinishWorker>();
    }

    /// <summary>Runs <paramref name="checks" /> checks of the Target finish job at once while another change holds the project's row.</summary>
    private Task CheckWhileHeldAsync(int checks) =>
        WhileHeldAsync(Enumerable.Range(0, checks).Select(_ => (Func<Task>)(() => _cast.Workspace.Server.RunCheckAsync<PastTargetFinishWorker>())).ToArray());

    /// <summary>Starts <paramref name="changes" /> at once while another change holds the project's row, so they queue for it in either order.</summary>
    private async Task WhileHeldAsync(params Func<Task>[] changes)
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {_cast.ProjectId} FOR NO KEY UPDATE", Ct);
        Task running = Task.WhenAll(changes.Select(change => Task.Run(change, Ct)));
        await Task.Delay(HELD, TimeProvider.System, Ct);
        await held.CommitAsync(Ct);
        await running;
    }

    /// <summary>A browser signed in as <paramref name="member" /> now, whose session the moved clock has not ended.</summary>
    private CookieContainer BrowserOf(TestWorkspace.Member member) => _cast.Workspace.Server.CreateSessionBrowser(member.Id);

    private IProjectService Projects(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IProjectService>(BrowserOf(member));
}
