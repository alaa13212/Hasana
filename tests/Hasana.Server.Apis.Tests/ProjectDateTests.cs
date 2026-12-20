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

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _sami = null!;
    private TestWorkspace.Member _dina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _guest = null!;
    private TestWorkspace.Member _omar = null!;
    private long _studio;
    private long _art;
    private long _project;

    /// <summary>Lina leads Studio, above Art; Sami leads Art, Dina dispatches it, Mona and Huda work in it and Mona owns the project; the guest and Omar do not work on it.</summary>
    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        MoveTo(TODAY);
        _studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", _studio);
        _lina = await _workspace.AddPersonToAsync("Lina Farouk", (_studio, TeamRole.Lead));
        _sami = await _workspace.AddPersonToAsync("Sami Nasser", (_art, TeamRole.Lead));
        _dina = await _workspace.AddPersonToAsync("Dina Saleh", (_art, TeamRole.Dispatcher));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _guest = await _workspace.AddPersonToAsync("Rami Guest", (_art, TeamRole.Guest));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_new_Delivery_project_has_no_dates_and_anyone_who_works_on_the_team_s_projects_sets_and_changes_both()
    {
        Assert.Equal(ProjectDates.None, await DatesAsync(_omar));

        await SetAsync(_huda, (START, FINISH));
        Assert.Equal(new ProjectDates(START, FINISH, FINISH, IsLate: false), await DatesAsync(_omar));

        await Projects(_sami).SetDatesAsync(new ProjectDatesForm { ProjectId = _project, Start = new DateUpdate(null) }, Ct);
        Assert.Equal(new ProjectDates(null, FINISH, FINISH, IsLate: false), await DatesAsync(_omar));
    }

    [Fact]
    public async Task Those_who_do_not_work_on_the_team_s_projects_a_Backlog_and_a_start_after_the_Target_finish_are_refused()
    {
        long backlog = await _mona.CreateBacklogAsync("Chores", _art);
        await SetAsync(_mona, (START, FINISH));

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => SetAsync(_guest, (START, MOVED_FINISH)));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => SetAsync(_omar, (START, MOVED_FINISH)));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectDatesNeedDeliveryProject,
            () => Projects(_mona).SetDatesAsync(new ProjectDatesForm { ProjectId = backlog, TargetFinish = new DateUpdate(FINISH) }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectStartAfterTargetFinish, () => SetAsync(_mona, (FINISH.AddDays(1), FINISH)));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectStartAfterTargetFinish,
            () => Projects(_mona).SetDatesAsync(new ProjectDatesForm { ProjectId = _project, TargetFinish = new DateUpdate(START.AddDays(-1)) }, Ct));

        Assert.Equal(new ProjectDates(START, FINISH, FINISH, IsLate: false), await DatesAsync(_omar));
    }

    [Fact]
    public async Task The_first_Target_finish_is_kept_beside_a_moved_one_and_through_a_clear()
    {
        await SetAsync(_mona, (START, FINISH));
        await SetTargetFinishAsync(_mona, MOVED_FINISH);

        ProjectDates moved = await DatesAsync(_omar);
        Assert.Equal((FINISH, MOVED_FINISH, true), (moved.FirstTargetFinish, moved.TargetFinish, moved.IsMoved));

        await SetTargetFinishAsync(_mona, null);
        ProjectDates cleared = await DatesAsync(_omar);
        Assert.Equal((FINISH, null, false), (cleared.FirstTargetFinish, cleared.TargetFinish, cleared.IsMoved));

        await SetTargetFinishAsync(_mona, MOVED_FINISH.AddDays(7));
        Assert.Equal(new ProjectDates(START, MOVED_FINISH.AddDays(7), FINISH, IsLate: false), await DatesAsync(_omar));
        Assert.True((await DatesAsync(_omar)).IsMoved);

        await SetTargetFinishAsync(_mona, FINISH);
        Assert.False((await DatesAsync(_omar)).IsMoved);
    }

    [Fact]
    public async Task Each_date_move_is_in_the_Project_activity_with_who_and_both_dates()
    {
        await SetAsync(_mona, (START, FINISH));
        await SetAsync(_mona, (START, FINISH));
        await SetTargetFinishAsync(_huda, MOVED_FINISH);
        await Projects(_huda).SetDatesAsync(new ProjectDatesForm { ProjectId = _project, Start = new DateUpdate(null) }, Ct);

        IReadOnlyList<ProjectActivityView> entries = await _workspace.Server.Api<IProjectOverviewService>(BrowserOf(_omar)).GetActivityAsync(_project, Ct);
        Assert.Equal(
        [
            (ProjectActivityKind.StartDateMoved, _huda.Id, (DateOnly?)START, (DateOnly?)null),
            (ProjectActivityKind.TargetFinishMoved, _huda.Id, FINISH, MOVED_FINISH),
            (ProjectActivityKind.TargetFinishMoved, _mona.Id, null, FINISH),
            (ProjectActivityKind.StartDateMoved, _mona.Id, null, START),
        ], entries.Where(IsDateMove).Select(entry => (entry.Kind, entry.Actor.Id, entry.FromDate, entry.ToDate)));
    }

    [Fact]
    public async Task An_open_Delivery_project_past_its_Target_finish_is_late_in_its_header_the_project_lists_and_Search_archived_too_until_completed()
    {
        await SetAsync(_mona, (START, FINISH));
        Assert.False((await DatesAsync(_omar)).IsLate);
        Assert.False(await IsListedLateAsync(_omar));

        MoveTo(FINISH);
        Assert.False((await DatesAsync(_omar)).IsLate);

        MoveTo(FINISH.AddDays(1));
        Assert.True((await DatesAsync(_omar)).IsLate);
        Assert.True(await IsListedLateAsync(_omar));
        Assert.True((await Projects(_omar).GetActiveProjectsAsync(Ct)).Single(project => project.Id == _project).IsLate);
        Assert.True(await IsFoundLateAsync(_omar));

        await Projects(_mona).SetArchivedAsync(new ProjectArchiveForm { ProjectId = _project, IsArchived = true }, Ct);
        Assert.True((await DatesAsync(_omar)).IsLate);
        Assert.True(await IsListedLateAsync(_omar));
        await Projects(_mona).SetArchivedAsync(new ProjectArchiveForm { ProjectId = _project, IsArchived = false }, Ct);

        await PostCompleteAsync();
        Assert.False((await DatesAsync(_omar)).IsLate);
        Assert.False(await IsListedLateAsync(_omar));
        Assert.False(await IsFoundLateAsync(_omar));
    }

    [Fact]
    public async Task An_archived_open_project_is_told_of_when_its_Target_finish_passes()
    {
        await SetAsync(_mona, (START, FINISH));
        await Projects(_mona).SetArchivedAsync(new ProjectArchiveForm { ProjectId = _project, IsArchived = true }, Ct);

        await CheckOnAsync(FINISH.AddDays(1));

        Assert.Single(await PastTargetFinishNoticesAsync(_sami));
        Assert.Single(await PastTargetFinishNoticesAsync(_mona));
    }

    [Fact]
    public async Task The_Project_owner_and_the_owning_team_s_own_lead_are_told_once_when_the_Target_finish_passes_with_no_early_warning()
    {
        await SetAsync(_mona, (START, FINISH));
        await CheckOnAsync(FINISH);
        Assert.Empty(await PastTargetFinishNoticesAsync(_mona));

        await CheckOnAsync(FINISH.AddDays(1));
        await CheckOnAsync(FINISH.AddDays(2));

        foreach (TestWorkspace.Member told in new[] { _mona, _sami })
        {
            InboxItemView notice = Assert.Single(await PastTargetFinishNoticesAsync(told));
            Assert.Equal((_project, $"The project {Isolated("Spring release")} passed its Target finish"), (notice.ProjectId, notice.Text));
        }

        await _workspace.Server.Api<IPersonLanguageService>(BrowserOf(_sami)).SaveAsync(Language.ARABIC, Ct);
        Assert.Equal($"تجاوز المشروع {Isolated("Spring release")} موعد الانتهاء المستهدف", Assert.Single(await PastTargetFinishNoticesAsync(_sami)).Text);
        foreach (TestWorkspace.Member untold in new[] { _lina, _dina, _huda })
            Assert.Empty(await PastTargetFinishNoticesAsync(untold));
    }

    [Fact]
    public async Task With_no_lead_of_its_own_the_owning_team_s_nearest_ancestor_lead_is_told_and_once_when_also_the_Project_owner()
    {
        await RemoveLeadAsync(_sami);
        await Projects(_mona).SetOwnerAsync(new ProjectOwnerForm { ProjectId = _project, PersonId = _lina.Id }, Ct);
        await SetAsync(_mona, (START, FINISH));

        await CheckOnAsync(FINISH.AddDays(1));

        Assert.Single(await PastTargetFinishNoticesAsync(_lina));
        Assert.Empty(await PastTargetFinishNoticesAsync(_mona));
        Assert.Empty(await PastTargetFinishNoticesAsync(_sami));
    }

    [Fact]
    public async Task A_Target_finish_moved_later_is_told_again_when_the_new_one_passes_too()
    {
        await SetAsync(_mona, (START, FINISH));
        await CheckOnAsync(FINISH.AddDays(1));
        await SetTargetFinishAsync(_huda, MOVED_FINISH);
        Assert.False((await DatesAsync(_omar)).IsLate);
        await CheckOnAsync(MOVED_FINISH);

        Assert.Single(await PastTargetFinishNoticesAsync(_sami));

        await CheckOnAsync(MOVED_FINISH.AddDays(1));
        await CheckOnAsync(MOVED_FINISH.AddDays(2));

        Assert.Equal(2, (await PastTargetFinishNoticesAsync(_sami)).Count);
        Assert.Equal(2, (await PastTargetFinishNoticesAsync(_mona)).Count);
    }

    [Fact]
    public async Task A_Target_finish_set_to_a_date_already_passed_tells_at_once_all_but_whoever_set_it()
    {
        await SetTargetFinishAsync(_sami, TODAY.AddDays(-1));
        await CheckOnAsync(TODAY);

        Assert.Single(await PastTargetFinishNoticesAsync(_mona));
        Assert.Empty(await PastTargetFinishNoticesAsync(_sami));
        Assert.True((await DatesAsync(_omar)).IsLate);
    }

    [Fact]
    public async Task A_completed_project_is_not_told_of_and_reopening_it_past_its_Target_finish_tells_all_but_whoever_reopened_it()
    {
        await SetAsync(_mona, (START, FINISH));
        await CheckOnAsync(FINISH.AddDays(1));
        await PostCompleteAsync();
        await SetTargetFinishAsync(_mona, MOVED_FINISH);
        await CheckOnAsync(MOVED_FINISH.AddDays(1));

        Assert.Single(await PastTargetFinishNoticesAsync(_sami));

        await Projects(_mona).SetCompletedAsync(new ProjectCompletionForm { ProjectId = _project, IsCompleted = false }, Ct);
        await CheckOnAsync(MOVED_FINISH.AddDays(2));

        Assert.Equal(2, (await PastTargetFinishNoticesAsync(_sami)).Count);
        Assert.Single(await PastTargetFinishNoticesAsync(_mona));
    }

    [Fact]
    public async Task A_completed_project_that_passed_its_Target_finish_while_open_is_told_of_again_on_reopening()
    {
        await SetAsync(_mona, (START, FINISH));
        await CheckOnAsync(FINISH.AddDays(1));
        await PostCompleteAsync();

        await Projects(_sami).SetCompletedAsync(new ProjectCompletionForm { ProjectId = _project, IsCompleted = false }, Ct);

        Assert.Equal(2, (await PastTargetFinishNoticesAsync(_mona)).Count);
        Assert.Single(await PastTargetFinishNoticesAsync(_sami));
    }

    [Fact]
    public async Task Two_checks_at_once_tell_once()
    {
        await SetAsync(_mona, (START, FINISH));
        for (int race = 0; race < RACES; race++)
        {
            DateOnly finish = FINISH.AddDays(7 * race);
            await SetTargetFinishAsync(_huda, finish);
            MoveTo(finish.AddDays(1));

            await CheckWhileHeldAsync(checks: 2);

            Assert.Equal(race + 1, (await PastTargetFinishNoticesAsync(_sami)).Count);
        }
    }

    [Fact]
    public async Task Two_people_moving_the_Target_finish_at_once_each_record_the_date_they_moved_it_from()
    {
        await SetAsync(_mona, (START, FINISH));
        for (int race = 0; race < RACES; race++)
        {
            DateOnly monaFinish = MOVED_FINISH.AddDays(2 * race);
            DateOnly hudaFinish = monaFinish.AddDays(1);
            DateOnly? before = (await DatesAsync(_omar)).TargetFinish;

            await WhileHeldAsync(() => SetTargetFinishAsync(_mona, monaFinish), () => SetTargetFinishAsync(_huda, hudaFinish));

            IReadOnlyList<ProjectActivityView> moves = await _workspace.Server.Api<IProjectOverviewService>(BrowserOf(_omar)).GetActivityAsync(_project, Ct);
            ProjectActivityView[] latest = moves.Where(entry => entry.Kind == ProjectActivityKind.TargetFinishMoved).Take(2).Reverse().ToArray();
            Assert.Equal(before, latest[0].FromDate);
            Assert.Equal(latest[0].ToDate, latest[1].FromDate);
            Assert.Equal(latest[1].ToDate, (await DatesAsync(_omar)).TargetFinish);
            Assert.Equal(new DateOnly?[] { monaFinish, hudaFinish }, latest.Select(entry => entry.ToDate).Order());
        }
    }

    [Fact]
    public async Task The_Target_finish_check_and_a_move_of_the_Target_finish_at_once_leave_the_moved_one_to_be_told_of_when_it_passes()
    {
        await SetAsync(_mona, (START, FINISH));
        for (int race = 0; race < RACES; race++)
        {
            DateOnly passed = (await DatesAsync(_omar)).TargetFinish!.Value;
            DateOnly moved = passed.AddDays(7);
            MoveTo(passed.AddDays(1));
            int toldBefore = (await PastTargetFinishNoticesAsync(_sami)).Count;

            await WhileHeldAsync(() => _workspace.Server.RunCheckAsync<PastTargetFinishWorker>(), () => SetTargetFinishAsync(_huda, moved));

            Assert.InRange((await PastTargetFinishNoticesAsync(_sami)).Count, toldBefore, toldBefore + 1);
            Assert.False((await DatesAsync(_omar)).IsLate);
            int toldAfterRace = (await PastTargetFinishNoticesAsync(_sami)).Count;

            await CheckOnAsync(moved.AddDays(1));
            Assert.Equal(toldAfterRace + 1, (await PastTargetFinishNoticesAsync(_sami)).Count);
        }
    }

    private static bool IsDateMove(ProjectActivityView entry) => entry.Kind is ProjectActivityKind.StartDateMoved or ProjectActivityKind.TargetFinishMoved;

    private static string Isolated(string name) => $"{ISOLATE_START}{name}{ISOLATE_END}";

    private Task SetAsync(TestWorkspace.Member member, (DateOnly? Start, DateOnly? TargetFinish) dates) =>
        Projects(member).SetDatesAsync(new ProjectDatesForm { ProjectId = _project, Start = new DateUpdate(dates.Start), TargetFinish = new DateUpdate(dates.TargetFinish) }, Ct);

    private Task SetTargetFinishAsync(TestWorkspace.Member member, DateOnly? targetFinish) =>
        Projects(member).SetDatesAsync(new ProjectDatesForm { ProjectId = _project, TargetFinish = new DateUpdate(targetFinish) }, Ct);

    private async Task<ProjectDates> DatesAsync(TestWorkspace.Member member) =>
        (await Projects(member).GetProjectAsync(new ProjectQuery { ProjectId = _project, IsHeaderOnly = true }, Ct)).Dates;

    private async Task<bool> IsFoundLateAsync(TestWorkspace.Member member) =>
        (await _workspace.Server.Api<ISearchService>(BrowserOf(member)).SearchAsync(new SearchForm { Text = "Spring release" }, Ct)).Projects.Items.Single(project => project.Id == _project).IsLate;

    private async Task<bool> IsListedLateAsync(TestWorkspace.Member member) => (await Projects(member).GetProjectsAsync(Ct)).Single(project => project.Id == _project).IsLate;

    private Task<long> PostCompleteAsync() =>
        _workspace.Server.Api<IStatusUpdateService>(BrowserOf(_mona))
            .PostAsync(new NewStatusUpdateForm { ProjectId = _project, Value = StatusUpdateValue.Complete, Title = "Done", CurrentProgress = "Shipped.", NextSteps = "None." }, Ct);

    private async Task RemoveLeadAsync(TestWorkspace.Member lead)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.TeamMemberships.Where(membership => membership.PersonId == lead.Id).ExecuteUpdateAsync(set => set.SetProperty(membership => membership.Role, TeamRole.Member), Ct);
    }

    private async Task<IReadOnlyList<InboxItemView>> PastTargetFinishNoticesAsync(TestWorkspace.Member member) =>
        (await _workspace.Server.Api<IInboxService>(BrowserOf(member)).GetItemsAsync(InboxQueue.Activity, Ct)).Where(item => item.Kind == NoticeKind.PastTargetFinish).ToList();

    /// <summary>Moves the clock to nine in the morning of <paramref name="day" /> in Riyadh and runs one check of the Target finish job.</summary>
    private Task CheckOnAsync(DateOnly day)
    {
        MoveTo(day);
        return _workspace.Server.RunCheckAsync<PastTargetFinishWorker>();
    }

    /// <summary>Moves the clock to nine in the morning of <paramref name="day" /> in Riyadh.</summary>
    private void MoveTo(DateOnly day) => _workspace.Server.Clock.SetUtcNow(new DateTimeOffset(day.ToDateTime(new TimeOnly(6, 0)), TimeSpan.Zero));

    /// <summary>Runs <paramref name="checks" /> checks of the Target finish job at once while another change holds the project's row.</summary>
    private Task CheckWhileHeldAsync(int checks) =>
        WhileHeldAsync(Enumerable.Range(0, checks).Select(_ => (Func<Task>)(() => _workspace.Server.RunCheckAsync<PastTargetFinishWorker>())).ToArray());

    /// <summary>Starts <paramref name="changes" /> at once while another change holds the project's row, so they queue for it in either order.</summary>
    private async Task WhileHeldAsync(params Func<Task>[] changes)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {_project} FOR NO KEY UPDATE", Ct);
        Task running = Task.WhenAll(changes.Select(change => Task.Run(change, Ct)));
        await Task.Delay(HELD, TimeProvider.System, Ct);
        await held.CommitAsync(Ct);
        await running;
    }

    /// <summary>A browser signed in as <paramref name="member" /> now, whose session the moved clock has not ended.</summary>
    private CookieContainer BrowserOf(TestWorkspace.Member member) => _workspace.Server.CreateSessionBrowser(member.Id);

    private IProjectService Projects(TestWorkspace.Member member) => _workspace.Server.Api<IProjectService>(BrowserOf(member));
}
