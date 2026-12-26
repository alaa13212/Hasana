using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Reports;
using Hasana.Application.Reviews;
using Hasana.Application.Settings;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Who a Report's reviews waited for, and who sees them by name. Reviews asked on Tuesday 8 December 2026 at noon are due on the 10th.</summary>
[Collection<OrganisationTests>]
public sealed class ReviewerTableTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private EngineeringCast _teams = null!;

    /// <summary>A task of Mona's in the project.</summary>
    private long _task;

    private ArtReviewersCast Cast => _teams.Art;

    private TestWorkspace.Member Omar => _teams.Omar;

    private IOrganisationSettingsService Settings => Cast.Workspace.Server.Api<IOrganisationSettingsService>(Cast.Workspace.Admin.Browser);

    public async ValueTask InitializeAsync()
    {
        _teams = await EngineeringCast.StartAsync(postgres);
        _task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await Cast.DisposeAsync();

    [Fact]
    public async Task Each_reviewer_has_asked_late_answer_late_by_and_waiting_and_everyone_counts_each_review_once()
    {
        await Cast.Mona.RequestApprovalAsync(_task, Cast.Sara, Cast.Huda);
        GoTo(9);
        await ApproveAsync(Cast.Sara);
        GoTo(14);

        WorkReport report = await ReadProjectAsync(Cast.Lina);

        ReviewerTable table = report.Awaited!;
        Assert.Equal([
            ("Sara Nasser", new ReviewFigures { Asked = 1, TypicalAnswer = TimeSpan.FromDays(1), Listed = ReportNumberSet.Of(ReportNumber.Asked, ReportNumber.Answered) }),
            ("Huda Karim", new ReviewFigures { Asked = 1, Late = 1, TypicalDaysLate = 2, Waiting = 1, WaitingLate = 1, Listed = ReportNumberSet.Of(ReportNumber.Asked, ReportNumber.Late, ReportNumber.Waiting) }),
        ], table.Rows.Select(row => (row.Reviewer.Name, row.Figures)));
        Assert.Equal(new ReviewFigures { Asked = 2, Late = 1, TypicalAnswer = TimeSpan.FromDays(1), TypicalDaysLate = 2, Waiting = 1, WaitingLate = 1, Listed = ReportNumberSet.Of(ReportNumber.Asked, ReportNumber.Late, ReportNumber.Answered, ReportNumber.Waiting) }, table.Everyone);
        Assert.Equal(report.Reviews, table.Everyone);
        Assert.Null(report.Given);
    }

    [Fact]
    public async Task A_review_handed_over_is_late_for_whoever_answered_it_and_their_time_starts_when_it_reached_them()
    {
        await Cast.Mona.RequestApprovalAsync(_task, Cast.Sara);
        GoTo(13);
        await HandAsync(Cast.Sara, Cast.Huda);
        GoTo(14);
        await ApproveAsync(Cast.Huda);

        ReviewerTable table = (await ReadProjectAsync(Cast.Lina)).Awaited!;

        Assert.Equal([("Sara Nasser", 1, 0, null), ("Huda Karim", 1, 1, TimeSpan.FromDays(1))],
            table.Rows.Select(row => (row.Reviewer.Name, row.Figures.Asked, row.Figures.Late, row.Figures.TypicalAnswer)));
        Assert.Equal((1, 1, TimeSpan.FromDays(4)), (table.Everyone.Asked, table.Everyone.Late, table.Everyone.TypicalAnswer));
    }

    [Fact]
    public async Task A_review_late_before_routing_stays_late_for_the_team_and_GitHub_and_former_members_stand_last()
    {
        await AskTeamAsync(Cast.Mona, (_task, Cast.ArtId));
        GoTo(14);
        await RouteAsync(Cast.Lina, (_task, Cast.Sara));
        await AddAskAsync(null);
        await AddAskAsync(Cast.Huda.Id);
        await DeactivateAsync(Cast.Huda);

        WorkReport report = await ReadTeamAsync(Cast.Lina);

        Assert.Equal([(ReviewerKind.Person, "Sara Nasser", 0), (ReviewerKind.UnroutedTeam, "Art", 1), (ReviewerKind.GitHub, null, 0), (ReviewerKind.FormerMembers, null, 0)],
            report.Awaited!.Rows.Select(row => (row.Reviewer.Kind, row.Reviewer.Name, row.Figures.Late)));
        Assert.Equal([ReviewerKind.Person, ReviewerKind.UnroutedTeam, ReviewerKind.FormerMembers], report.Given!.Rows.Select(row => row.Reviewer.Kind));
        Assert.Equal((3, 2), (report.Awaited.Everyone.Asked, report.Given.Everyone.Asked));
    }

    [Fact]
    public async Task A_team_gives_the_reviews_of_its_people_and_those_below_on_any_team_s_tasks_and_waits_for_those_on_its_own()
    {
        long characters = await Cast.Workspace.CreateTeamAsync("Characters", Cast.ArtId);
        TestWorkspace.Member dina = await Cast.Workspace.AddPersonToAsync("Dina Fares", (characters, TeamRole.Member));
        long secret = await Omar.CreateProjectAsync("Secret", (_teams.TeamId, ItemVisibility.Private));
        long theirs = await Omar.QuickAddOwnAsync(secret, "Build the hero");
        await AskTeamAsync(Omar, (theirs, Cast.ArtId));
        await RouteAsync(Cast.Lina, (theirs, Cast.Sara));
        long more = await Omar.QuickAddOwnAsync(secret, "Build the villain");
        await AskTeamAsync(Omar, (more, characters));
        await RouteAsync(Cast.Lina, (more, dina));
        await AskTeamAsync(Cast.Mona, (_task, _teams.TeamId));
        await RouteAsync(Omar, (_task, Omar));

        WorkReport report = await ReadTeamAsync(Cast.Lina);

        Assert.Equal(["Art", "Characters", "Dina Fares", "Sara Nasser"], NamesIn(report.Given!));
        Assert.Equal((2, 1), (report.Given!.Everyone.Asked, report.Awaited!.Everyone.Asked));
        Assert.Equal([(ReviewerKind.Others, null), (ReviewerKind.UnroutedTeam, "Engineering")], report.Awaited.Rows.Select(row => (row.Reviewer.Kind, row.Reviewer.Name)));
    }

    [Fact]
    public async Task Someone_who_left_is_a_former_member_of_what_the_team_gives_until_they_left_and_keeps_a_row_where_it_waits()
    {
        await Cast.Mona.RequestApprovalAsync(_task, Cast.Sara);
        GoTo(9);
        await Cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _teams.TeamId, PersonId = Cast.Sara.Id, Role = TeamRole.Member }, Ct);
        await Cast.Workspace.Admin.Teams.RemoveMemberAsync(Cast.ArtId, Cast.Sara.Id, Ct);
        GoTo(10);
        await AddAskAsync(Cast.Sara.Id);

        WorkReport report = await ReadTeamAsync(Cast.Workspace.Admin);

        Assert.Equal([(ReviewerKind.FormerMembers, null, 1)], report.Given!.Rows.Select(row => (row.Reviewer.Kind, row.Reviewer.Name, row.Figures.Asked)));
        Assert.Equal([(ReviewerKind.Person, "Sara Nasser", 2)], report.Awaited!.Rows.Select(row => (row.Reviewer.Kind, row.Reviewer.Name, row.Figures.Asked)));
        Assert.Equal([ReviewerKind.Others], (await ReadTeamAsync(Cast.Lina)).Awaited!.Rows.Select(row => row.Reviewer.Kind));

        await SetRoleAsync(Cast.Sara, TeamRole.Member);
        Assert.Equal([("Sara Nasser", 2)], (await ReadTeamAsync(Cast.Lina)).Given!.Rows.Select(row => (row.Reviewer.Name, row.Figures.Asked)));
    }

    [Fact]
    public async Task Names_are_seen_by_the_person_the_leads_of_their_teams_and_above_and_admins_and_others_see_one_row()
    {
        long studio = await Cast.Workspace.CreateTeamAsync("Studio");
        TestWorkspace.Member top = await Cast.Workspace.AddPersonToAsync("Tariq Aziz", (studio, TeamRole.Lead));
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
            await db.Teams.Where(team => team.Id == Cast.ArtId).ExecuteUpdateAsync(setters => setters.SetProperty(team => team.ParentId, studio), Ct);

        TestWorkspace.Member dispatcher = await Cast.Workspace.AddPersonToAsync("Dina Fares", (Cast.ArtId, TeamRole.Dispatcher));
        await Cast.Mona.RequestApprovalAsync(_task, Cast.Sara, Cast.Huda);

        foreach (TestWorkspace.Member reader in new[] { Cast.Lina, top, Cast.Workspace.Admin })
            Assert.Equal(["Huda Karim", "Sara Nasser"], NamesIn((await ReadProjectAsync(reader)).Awaited!));

        foreach (TestWorkspace.Member reader in new[] { dispatcher, Cast.Mona, Omar })
        {
            ReviewerTable seen = (await ReadProjectAsync(reader)).Awaited!;
            Assert.Equal([(new Reviewer(ReviewerKind.Others, null, null), 2)], seen.Rows.Select(row => (row.Reviewer, row.Figures.Asked)));
            Assert.Equal(2, seen.Everyone.Asked);
        }

        Assert.Equal([(new Reviewer(ReviewerKind.Person, Cast.Sara.Id, "Sara Nasser"), 1), (new Reviewer(ReviewerKind.Others, null, null), 1)],
            (await ReadProjectAsync(Cast.Sara)).Awaited!.Rows.Select(row => (row.Reviewer, row.Figures.Asked)));
    }

    [Fact]
    public async Task With_named_figures_off_each_person_sees_only_their_own_and_the_totals()
    {
        await Cast.Mona.RequestApprovalAsync(_task, Cast.Sara, Cast.Lina);
        OrganisationSettingsForm form = (await Settings.GetAsync(Ct)).ToForm();
        Assert.True(form.HasNamedFigures);
        form.HasNamedFigures = false;
        await Settings.ChangeAsync(form, Ct);

        ReviewerTable admins = (await ReadProjectAsync(Cast.Workspace.Admin)).Awaited!;
        ReviewerTable leads = (await ReadTeamAsync(Cast.Lina)).Given!;

        Assert.Equal([ReviewerKind.Others], admins.Rows.Select(row => row.Reviewer.Kind));
        Assert.Equal([(ReviewerKind.Person, "Lina Haddad"), (ReviewerKind.Others, null)], leads.Rows.Select(row => (row.Reviewer.Kind, row.Reviewer.Name)));
        Assert.Equal((2, 2), (admins.Everyone.Asked, leads.Everyone.Asked));
    }

    [Fact]
    public async Task A_portfolio_has_one_table_for_what_the_reader_may_read_and_a_person_s_own_Report_has_none()
    {
        IPortfolioService portfolios = Cast.Workspace.Server.Api<IPortfolioService>(Cast.Lina.Browser);
        long secret = await Cast.Mona.CreateProjectAsync("Secret", (Cast.ArtId, ItemVisibility.Private));
        long portfolio = await portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Launches", TeamId = Cast.ArtId }, Ct);
        await portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = portfolio, AddedProjectIds = [Cast.ProjectId, secret] }, Ct);
        await Cast.Mona.RequestApprovalAsync(_task, Cast.Sara);
        await Cast.Mona.RequestApprovalAsync(await Cast.Mona.QuickAddOwnAsync(secret, "Hush"), Cast.Sara);

        WorkReport lina = await ReportsOf(Cast.Lina).GetPortfolioAsync(portfolio, new ReportQuery(), Ct);
        WorkReport omar = await ReportsOf(Omar).GetPortfolioAsync(portfolio, new ReportQuery(), Ct);
        WorkReport own = await ReportsOf(Cast.Sara).GetMineAsync(new ReportQuery(), Ct);

        Assert.Equal((2, 1), (lina.Awaited!.Everyone.Asked, omar.Awaited!.Everyone.Asked));
        Assert.Equal((null, null, null), (lina.Given, own.Awaited, own.Given));
    }

    [Fact]
    public async Task Rows_count_the_asks_of_the_reviews_first_asked_in_the_period()
    {
        await Cast.Mona.RequestApprovalAsync(_task, Cast.Sara);
        GoTo(14);
        await HandAsync(Cast.Sara, Cast.Huda);

        ReportQuery later = new() { Period = ReportPeriod.OwnDates, From = new DateOnly(2026, 12, 13), To = new DateOnly(2026, 12, 14) };
        WorkReport report = await ReportsOf(Cast.Lina).GetTeamAsync(Cast.ArtId, later, Ct);

        Assert.Equal((0, 0), (report.Awaited!.Everyone.Asked, report.Given!.Everyone.Asked));
        Assert.Empty(report.Awaited.Rows.Concat(report.Given.Rows));
    }

    [Fact]
    public async Task A_guest_is_none_of_the_team_s_people_and_its_lead_reads_no_figures_of_theirs_by_name()
    {
        await SetRoleAsync(Omar, TeamRole.Guest);
        await Cast.Mona.RequestApprovalAsync(_task, Cast.Sara);
        await AddAskAsync(Omar.Id);

        WorkReport report = await ReadTeamAsync(Cast.Lina);

        Assert.Equal(["Sara Nasser"], report.Given!.Rows.Select(row => row.Reviewer.Name));
        Assert.Equal([(ReviewerKind.Person, "Sara Nasser"), (ReviewerKind.Others, null)], report.Awaited!.Rows.Select(row => (row.Reviewer.Kind, row.Reviewer.Name)));

        await Cast.Workspace.Admin.Teams.RemoveMemberAsync(Cast.ArtId, Omar.Id, Ct);
        Assert.Equal(["Sara Nasser"], (await ReadTeamAsync(Cast.Lina)).Given!.Rows.Select(row => row.Reviewer.Name));
    }

    [Fact]
    public async Task A_member_made_a_guest_is_a_former_member_of_what_the_team_gives_until_then()
    {
        await Cast.Mona.RequestApprovalAsync(_task, Cast.Sara);
        GoTo(9);
        await SetRoleAsync(Cast.Sara, TeamRole.Guest);
        GoTo(10);
        await AddAskAsync(Cast.Sara.Id);
        await Cast.Workspace.Admin.Teams.RemoveMemberAsync(Cast.ArtId, Cast.Sara.Id, Ct);

        WorkReport report = await ReadTeamAsync(Cast.Lina);

        Assert.Equal([(ReviewerKind.FormerMembers, null, 1)], report.Given!.Rows.Select(row => (row.Reviewer.Kind, row.Reviewer.Name, row.Figures.Asked)));
    }

    [Fact]
    public async Task A_review_counts_once_in_a_row_it_came_to_more_than_once()
    {
        await Cast.Mona.RequestApprovalAsync(_task, Cast.Sara);
        GoTo(9);
        await HandAsync(Cast.Sara, Cast.Huda);
        GoTo(10);
        await HandAsync(Cast.Huda, Cast.Sara);
        GoTo(14);

        ReviewerTable named = (await ReadProjectAsync(Cast.Lina)).Awaited!;
        ReviewerTable unnamed = (await ReadProjectAsync(Omar)).Awaited!;

        ReviewFigures waiting = new() { Asked = 1, Late = 1, TypicalDaysLate = 2, Waiting = 1, WaitingLate = 1, Listed = ReportNumberSet.Of(ReportNumber.Asked, ReportNumber.Late, ReportNumber.Waiting) };
        Assert.Equal([("Sara Nasser", waiting), ("Huda Karim", new ReviewFigures { Asked = 1, Listed = ReportNumberSet.Of(ReportNumber.Asked) })], named.Rows.Select(row => (row.Reviewer.Name, row.Figures)));
        Assert.Equal([(ReviewerKind.Others, waiting with { Listed = default })], unnamed.Rows.Select(row => (row.Reviewer.Kind, row.Figures)));

        await ApproveAsync(Cast.Sara);
        ReviewerTable answered = (await ReadProjectAsync(Omar)).Awaited!;
        Assert.Equal([(1, TimeSpan.FromDays(2))], answered.Rows.Select(row => (row.Figures.Asked, row.Figures.TypicalAnswer)));
        Assert.Equal(TimeSpan.FromDays(4), answered.Everyone.TypicalAnswer);
    }

    [Fact]
    public async Task Asks_past_one_page_are_all_counted()
    {
        const int asks = 1001;
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
        {
            db.RoundAsks.AddRange(Enumerable.Range(0, asks).Select(_ => new RoundAsk { TaskId = _task, PersonId = Cast.Sara.Id, AskedAt = Cast.Workspace.Server.Clock.GetUtcNow(), DueDate = new DateOnly(2026, 12, 16) }));
            await db.SaveChangesAsync(Ct);
        }

        WorkReport report = await ReadTeamAsync(Cast.Lina);

        Assert.Equal([asks, asks], report.Given!.Rows.Concat(report.Awaited!.Rows).Select(row => row.Figures.Asked));
        Assert.Equal((asks, asks), (report.Given.Everyone.Asked, report.Awaited.Everyone.Asked));
    }

    private static IEnumerable<string?> NamesIn(ReviewerTable table) => table.Rows.Select(row => row.Reviewer.Name).Order();

    private void GoTo(int day) => Cast.Workspace.Server.Clock.Advance(HasanaServer.START.AddDays(day - HasanaServer.START.Day) - Cast.Workspace.Server.Clock.GetUtcNow());

    private IReportService ReportsOf(TestWorkspace.Member reader) => Cast.Workspace.Server.Api<IReportService>(Cast.Workspace.Server.CreateSessionBrowser(reader.Id));

    private Task<WorkReport> ReadProjectAsync(TestWorkspace.Member reader) => ReportsOf(reader).GetProjectAsync(Cast.ProjectId, new ReportQuery(), Ct);

    private Task<WorkReport> ReadTeamAsync(TestWorkspace.Member reader) => ReportsOf(reader).GetTeamAsync(Cast.ArtId, new ReportQuery(), Ct);

    private static Task AskTeamAsync(TestWorkspace.Member author, (long Task, long TeamId) ask) =>
        author.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = ask.Task, Deliverables = [new DeliverableForm { TeamId = ask.TeamId }] }, Ct);

    private static async Task RouteAsync(TestWorkspace.Member by, (long Task, TestWorkspace.Member To) routing) =>
        await by.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = routing.Task, DeliverableId = await by.FirstDeliverableIdAsync(routing.Task), TargetId = routing.To.Id }, Ct);

    /// <summary>Asks the person with <paramref name="personId" />, or GitHub, on Mona's task.</summary>
    private async Task AddAskAsync(long? personId)
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        db.RoundAsks.Add(new RoundAsk { TaskId = _task, PersonId = personId, AskedAt = Cast.Workspace.Server.Clock.GetUtcNow(), DueDate = new DateOnly(2026, 12, 16) });
        await db.SaveChangesAsync(Ct);
    }

    private Task SetRoleAsync(TestWorkspace.Member member, TeamRole role) =>
        Cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.ArtId, PersonId = member.Id, Role = role }, Ct);

    private async Task HandAsync(TestWorkspace.Member from, TestWorkspace.Member to) =>
        await from.Reviews.HandAsync(new HandReviewForm { TaskId = _task, DeliverableId = await from.FirstDeliverableIdAsync(_task), TargetId = to.Id }, Ct);

    private async Task ApproveAsync(TestWorkspace.Member reviewer) =>
        await reviewer.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = await reviewer.FirstDeliverableIdAsync(_task), Round = 1, Verdict = Verdict.Approve }, Ct);

    private Task DeactivateAsync(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(member.Id, Ct);
}
