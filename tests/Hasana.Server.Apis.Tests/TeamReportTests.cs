using Hasana.Application.Intake;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Reports;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a team's Report counts. The clock starts on Tuesday 8 December 2026 at noon, and Friday and Saturday are outside the work week.</summary>
public sealed class TeamReportTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private EngineeringCast _teams = null!;

    private ArtReviewersCast Cast => _teams.Art;

    private TestWorkspace.Member Omar => _teams.Omar;

    private long EngineeringId => _teams.TeamId;

    public async ValueTask InitializeAsync() => _teams = await EngineeringCast.StartAsync(postgres);

    public async ValueTask DisposeAsync() => await Cast.DisposeAsync();

    [Fact]
    public async Task Each_team_that_had_a_task_gets_only_the_time_it_had_it_and_the_wait_in_its_own_Intake()
    {
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch the hero");
        GoTo(9);
        await Cast.Mona.RequestApprovalAsync(task, Cast.Sara);
        GoTo(10);
        await Cast.Mona.Reviews.CancelRequestAsync(task, Ct);
        await Cast.Mona.HandOffAsync(task, EngineeringId);
        GoTo(14);
        await Omar.AssignAsync(task, Omar.Id);
        GoTo(15);
        await CompleteAsync(Omar, task);

        WorkReport art = await ReadAsync(Cast.Mona, Cast.ArtId);
        WorkReport engineering = await ReadAsync(Omar, EngineeringId);
        WorkReport project = await Reports(Cast.Mona).GetProjectAsync(Cast.ProjectId, new ReportQuery(), Ct);

        Assert.Equal((1, TimeSpan.FromDays(2), 0.5, null), (art.Tasks.Completed, art.Tasks.Typical, art.Tasks.ReviewShare, art.Tasks.TypicalIntakeWait));
        Assert.Equal((1, TimeSpan.FromDays(1), 0, TimeSpan.FromDays(2)), (engineering.Tasks.Completed, engineering.Tasks.Typical, engineering.Tasks.ReviewShare, engineering.Tasks.TypicalIntakeWait));
        Assert.Equal((1, TimeSpan.FromDays(3), TimeSpan.FromDays(2)), (project.Tasks.Completed, project.Tasks.Typical, project.Tasks.TypicalIntakeWait));
        Assert.Equal((1, 0), (art.Reviews.Asked, engineering.Reviews.Asked));
    }

    [Fact]
    public async Task A_review_goes_with_its_task_to_another_team_and_stays_with_the_one_that_had_it_when_it_was_answered()
    {
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch the hero");
        await Cast.Mona.RequestApprovalAsync(task, Cast.Sara);
        Assert.Equal((1, 0), await AskedAsync());
        GoTo(9);
        await Cast.Mona.HandOffAsync(task, EngineeringId);
        Assert.Equal((0, 1), await AskedAsync());
        GoTo(10);
        await Cast.Sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = await Cast.Sara.FirstDeliverableIdAsync(task), Round = 1, Verdict = Verdict.RequestChanges, Comment = "Bolder" }, Ct);
        GoTo(13);
        await Omar.AssignAsync(task, Omar.Id);
        await Omar.HandOffAsync(task, Cast.ArtId);

        Assert.Equal((0, 1), await AskedAsync());
    }

    [Fact]
    public async Task A_review_whose_approval_returns_the_task_stays_with_the_team_that_waited_for_it()
    {
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch the hero");
        GoTo(9);
        await Cast.Mona.HandOffAsync(task, EngineeringId);
        await Omar.AssignAsync(task, Omar.Id);
        await Omar.RequestApprovalAsync(task, Cast.Mona);
        GoTo(10);
        await Cast.Mona.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = await Cast.Mona.FirstDeliverableIdAsync(task), Round = 1, Verdict = Verdict.Approve }, Ct);

        Assert.Equal(Cast.Mona.Id, (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Assignee?.Id);
        Assert.Equal((0, 1), await AskedAsync());
    }

    [Fact]
    public async Task A_team_that_only_forwarded_a_task_from_its_Intake_has_the_wait_and_no_completed_task()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch the hero");
        await Cast.Mona.AssignTeamAsync(task, Cast.ArtId);
        GoTo(9);
        await Cast.Workspace.Server.Api<IIntakeService>(Cast.Lina.Browser).ForwardAsync(new SendToTeamForm { TaskId = task, TeamId = EngineeringId }, Ct);
        GoTo(13);
        await Omar.AssignAsync(task, Omar.Id);
        GoTo(14);
        await CompleteAsync(Omar, task);

        CycleFigures art = (await ReadAsync(Cast.Mona, Cast.ArtId)).Tasks;
        CycleFigures engineering = (await ReadAsync(Omar, EngineeringId)).Tasks;

        Assert.Equal(new CycleFigures { TypicalIntakeWait = TimeSpan.FromDays(1), Listed = ReportNumberSet.Of(ReportNumber.IntakeWait) }, art);
        Assert.Equal((1, TimeSpan.FromDays(1), TimeSpan.FromDays(2)), (engineering.Completed, engineering.Typical, engineering.TypicalIntakeWait));
    }

    [Fact]
    public async Task A_person_who_takes_a_task_along_to_another_team_leaves_each_team_its_part()
    {
        await AddMembershipAsync(Cast.Mona, EngineeringId);
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch the hero");
        GoTo(9);
        await Cast.Mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = Cast.Mona.Id, TeamId = EngineeringId }, Ct);
        GoTo(14);
        await CompleteAsync(Cast.Mona, task);

        Assert.Equal((TimeSpan.FromDays(1), TimeSpan.FromDays(3)), ((await ReadAsync(Cast.Mona, Cast.ArtId)).Tasks.Typical, (await ReadAsync(Omar, EngineeringId)).Tasks.Typical));
    }

    [Fact]
    public async Task A_team_takes_in_the_teams_below_it_each_task_once()
    {
        long characters = await Cast.Workspace.CreateTeamAsync("Characters", Cast.ArtId);
        long props = await Cast.Workspace.CreateTeamAsync("Props", characters);
        TestWorkspace.Member dina = await Cast.Workspace.AddPersonToAsync("Dina Fares", (props, TeamRole.Lead));
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch the hero");
        GoTo(9);
        await Cast.Mona.HandOffAsync(task, props);
        await dina.AssignAsync(task, dina.Id);
        GoTo(14);
        await CompleteAsync(dina, task);

        CycleFigures art = (await ReadAsync(Cast.Mona, Cast.ArtId)).Tasks;

        Assert.Equal((1, TimeSpan.FromDays(4)), (art.Completed, art.Typical));
        Assert.Equal(TimeSpan.FromDays(3), (await ReadAsync(dina, props)).Tasks.Typical);
        Assert.Equal(TimeSpan.FromDays(3), (await ReadAsync(Cast.Lina, characters)).Tasks.Typical);
    }

    [Fact]
    public async Task Private_tasks_count_in_the_totals_of_a_reader_who_may_not_read_them()
    {
        long secret = await Omar.CreateProjectAsync("Secret", (EngineeringId, ItemVisibility.Private));
        long task = await Omar.QuickAddOwnAsync(secret, "Hush");
        await Omar.HandOffAsync(task, Cast.ArtId);
        await Cast.Lina.AssignAsync(task, Cast.Lina.Id);
        await Cast.Lina.RequestApprovalAsync(task, Omar);
        GoTo(9);
        await Omar.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = await Omar.FirstDeliverableIdAsync(task), Round = 1, Verdict = Verdict.Approve }, Ct);
        await CompleteAsync(Omar, task);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Cast.Mona.Tasks.GetTaskAsync(task, Ct));
        WorkReport report = await ReadAsync(Cast.Mona, Cast.ArtId);

        Assert.Equal((1, 1), (report.Tasks.Completed, report.Reviews.Asked));
    }

    [Fact]
    public async Task Tasks_whose_start_is_not_known_are_told_of_as_left_out_by_the_team_that_had_them()
    {
        long unplaced = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch the hero");
        long waiting = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Paint the hero");
        await Cast.Mona.AssignTeamAsync(waiting, EngineeringId);
        GoTo(9);
        await CompleteAsync(Cast.Mona, unplaced);
        await CompleteAsync(Cast.Mona, waiting);

        WorkReport art = await ReadAsync(Cast.Mona, Cast.ArtId);
        WorkReport engineering = await ReadAsync(Omar, EngineeringId);

        Assert.Equal((0, 1, 0, 1), (art.Tasks.Completed, art.LeftOut, engineering.Tasks.Completed, engineering.LeftOut));
    }

    [Fact]
    public async Task Members_of_the_team_or_a_team_above_and_admins_open_it_and_others_and_guests_are_refused()
    {
        long characters = await Cast.Workspace.CreateTeamAsync("Characters", Cast.ArtId);
        TestWorkspace.Member below = await Cast.Workspace.AddPersonToAsync("Dina Fares", (characters, TeamRole.Lead));
        TestWorkspace.Member guest = await Cast.Workspace.AddPersonToAsync("Guest Gamal", (Cast.ArtId, TeamRole.Guest));

        await ReadAsync(Cast.Mona, characters);
        await ReadAsync(Cast.Workspace.Admin, characters);
        foreach (TestWorkspace.Member outsider in new[] { Omar, below, guest })
            await TestWorkspace.AssertRefusedAsync(Refusal.ReportNotAllowed, () => ReadAsync(outsider, Cast.ArtId));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => ReadAsync(Cast.Mona, TestWorkspace.UNKNOWN_ID));
    }

    [Fact]
    public async Task A_glance_tells_what_the_Report_of_four_weeks_does_week_by_week_and_is_not_remembered()
    {
        await CompleteAsync(Cast.Mona, await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch the hero"));
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromDays(ReportGlance.DAYS_IN_WEEK));
        await Cast.Workspace.Server.Api<ITaskService>(Cast.Workspace.Server.CreateSessionBrowser(Cast.Mona.Id)).SetStatusAsync(
            new TaskStatusForm { TaskId = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Colour the hero"), Status = WorkStatus.Done }, Ct);
        ReportSubject art = new(ReportSubjectKind.Team, Cast.ArtId);
        ReportSubject spring = new(ReportSubjectKind.Project, Cast.ProjectId);

        ReportGlance team = await Reports(Cast.Mona).GetGlanceAsync(art, Ct);
        ReportGlance project = await Reports(Cast.Mona).GetGlanceAsync(spring, Ct);
        ReportGlance mine = await Reports(Cast.Mona).GetMyGlanceAsync(Ct);

        WorkReport report = await Reports(Omar).GetProjectAsync(Cast.ProjectId, new ReportQuery { Period = ReportPeriod.FourWeeks }, Ct);
        Assert.Equal((report.Dates, report.Tasks, report.TasksBefore, report.Reviews), (project.Dates, project.Tasks, project.TasksBefore, project.Reviews));
        Assert.All([team, project, mine], glance => Assert.Equal([0, 0, 1, 1], glance.CompletedByWeek));
        Assert.Empty((await Cast.Workspace.Server.Api<IReportListService>(Cast.Workspace.Server.CreateSessionBrowser(Cast.Mona.Id)).GetAsync(Ct)).Opened);
        await TestWorkspace.AssertRefusedAsync(Refusal.ReportNotAllowed, () => Reports(Omar).GetGlanceAsync(art, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Reports(Omar).GetGlanceAsync(spring with { Id = TestWorkspace.UNKNOWN_ID }, Ct));
    }

    [Fact]
    public async Task The_Report_is_answered_while_remembering_that_it_was_opened_has_to_wait()
    {
        await ReadAsync(Cast.Mona, Cast.ArtId);
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT id FROM opened_reports FOR UPDATE", Ct);

        Assert.Equal(0, (await ReadAsync(Cast.Mona, Cast.ArtId)).Tasks.Completed);
        await held.RollbackAsync(Ct);

        Assert.Equal([new ReportSubject(ReportSubjectKind.Team, Cast.ArtId)],
            (await Cast.Workspace.Server.Api<IReportListService>(Cast.Mona.Browser).GetAsync(Ct)).Opened.Select(report => report.Subject));
    }

    [Fact]
    public async Task The_Report_is_answered_when_the_database_fails_to_remember_that_it_was_opened()
    {
        await CompleteAsync(Cast.Mona, await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch the hero"));
        using (FailingWrites.Of(Cast.Workspace.Server, "INSERT INTO opened_reports "))
            Assert.Equal(1, (await ReadAsync(Cast.Mona, Cast.ArtId)).Tasks.Completed);

        Assert.Empty((await Cast.Workspace.Server.Api<IReportListService>(Cast.Mona.Browser).GetAsync(Ct)).Opened);
    }

    private static Task CompleteAsync(TestWorkspace.Member by, long task) => by.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);

    private void GoTo(int day) => Cast.Workspace.Server.Clock.Advance(HasanaServer.START.AddDays(day - HasanaServer.START.Day) - Cast.Workspace.Server.Clock.GetUtcNow());

    private IReportService Reports(TestWorkspace.Member reader) => Cast.Workspace.Server.Api<IReportService>(Cast.Workspace.Server.CreateSessionBrowser(reader.Id));

    private Task<WorkReport> ReadAsync(TestWorkspace.Member reader, long teamId) => Reports(reader).GetTeamAsync(teamId, new ReportQuery(), Ct);

    /// <summary>How many reviews the Reports of Art and of Engineering count.</summary>
    private async Task<(int Art, int Engineering)> AskedAsync() => ((await ReadAsync(Cast.Mona, Cast.ArtId)).Reviews.Asked, (await ReadAsync(Omar, EngineeringId)).Reviews.Asked);

    private async Task AddMembershipAsync(TestWorkspace.Member member, long teamId)
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        db.TeamMemberships.Add(new TeamMembership { TeamId = teamId, PersonId = member.Id, Role = TeamRole.Member });
        await db.SaveChangesAsync(Ct);
    }
}
