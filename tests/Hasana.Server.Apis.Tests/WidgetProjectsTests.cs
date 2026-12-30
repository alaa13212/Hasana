using Hasana.Application.Pins;
using Hasana.Application.HomePages;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>Which projects the Projects Widget lists, in what order, and what each row holds. Mona works in Art, whose Spring release is hers.</summary>
public sealed class WidgetProjectsTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly MONDAY = new(2026, 12, 14);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;

    public async ValueTask InitializeAsync() => _cast = await ArtTeamCast.StartAsync(postgres);

    public ValueTask DisposeAsync() => _cast.DisposeAsync();

    [Fact]
    public async Task Troubled_projects_lead_then_the_nearest_Target_finish_and_Backlogs_close_the_list()
    {
        await _cast.Mona.CreateBacklogAsync("Ideas", _cast.ArtId);
        await FinishingAsync("Later", new DateOnly(2027, 2, 1));
        await FinishingAsync("Soon", new DateOnly(2026, 12, 20));
        await FinishingAsync("Overdue", new DateOnly(2026, 12, 10));
        await PostAsync(await FinishingAsync("At risk", new DateOnly(2027, 3, 1)), StatusUpdateValue.AtRisk);
        long offTrack = await _cast.Mona.CreateProjectAsync("Off track", _cast.ArtId);
        await PostAsync(offTrack, StatusUpdateValue.OnTrack);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await PostAsync(offTrack, StatusUpdateValue.OffTrack);
        await PostAsync(await _cast.Mona.CreateProjectAsync("Finished", _cast.ArtId), StatusUpdateValue.Complete);
        await _cast.Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = await _cast.Mona.CreateProjectAsync("Put away", _cast.ArtId), IsArchived = true }, Ct);
        _cast.MoveTo(MONDAY);

        WidgetProjects shown = await ReadAsync(_cast.Mona);

        Assert.Equal(["Off track", "At risk", "Overdue", "Soon", "Later", "Spring release", "Ideas"], shown.Rows.Select(row => row.Name));
        Assert.Equal((true, 7, 0), (shown.HasTeams, shown.TotalCount, shown.PrivateCount));
        Assert.True(shown.Rows[2].Headline.IsLate);
        Assert.NotNull(shown.Rows[^1].Headline.Backlog);
    }

    [Fact]
    public async Task A_row_holds_the_latest_update_the_tasks_completed_the_next_Milestone_and_the_owner_and_says_when_its_update_is_late()
    {
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero"), Status = WorkStatus.Done }, Ct);
        long milestone = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Launch");
        await _cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = true }, Ct);
        await _cast.Workspace.Server.Api<IStatusUpdateService>(_cast.Mona.Browser).SetCadenceAsync(new StatusCadenceForm { ProjectId = _cast.ProjectId, Cadence = StatusCadence.Weekly }, Ct);
        await PostAsync(_cast.ProjectId, StatusUpdateValue.OnTrack);

        WidgetProjectRow row = Assert.Single((await ReadAsync(_cast.Mona)).Rows);

        Assert.Equal((_cast.ProjectId, "Art", StatusUpdateValue.OnTrack, "Week 1", false), (row.ProjectId, row.TeamName, row.Headline.Status.Value, row.LatestUpdate!.Title, row.Headline.Status.IsLate));
        Assert.Equal((2, 1, "Launch", _cast.Mona.Id), (row.Headline.TaskCount, row.Headline.CompletedTaskCount, row.Facts.Milestones!.Next!.Name, row.Facts.Owner!.Id));

        _cast.MoveTo(MONDAY.AddDays(14));

        Assert.True(Assert.Single((await ReadAsync(_cast.Mona)).Rows).Headline.Status.IsLate);
    }

    [Fact]
    public async Task What_I_pinned_is_listed_whatever_its_team_and_a_private_project_is_only_counted()
    {
        long sales = await _cast.Workspace.CreateTeamAsync("Sales");
        TestWorkspace.Member seller = await _cast.Workspace.AddPersonToAsync("Huda Nasser", (sales, TeamRole.Member));
        long pinned = await seller.CreateProjectAsync("New market", sales);
        await seller.CreateProjectAsync("Secret deal", (sales, ItemVisibility.Private));
        await _cast.Omar.Pins.PinAsync(NewPinForm.OfProject(pinned), Ct);

        WidgetProjects withoutTeams = await ReadAsync(_cast.Omar);
        WidgetProjects ofSales = await ReadAsync(_cast.Mona, sales);
        WidgetProjects both = await ReadAsync(_cast.Omar, _cast.ArtId);

        Assert.Equal((false, 0, "New market"), (withoutTeams.HasTeams, withoutTeams.PrivateCount, Assert.Single(withoutTeams.Rows).Name));
        Assert.Equal((true, 1, "New market"), (ofSales.HasTeams, ofSales.PrivateCount, Assert.Single(ofSales.Rows).Name));
        Assert.Equal(["New market", "Spring release"], both.Rows.Select(row => row.Name));
    }

    [Fact]
    public async Task The_first_ten_are_listed_and_all_of_them_when_asked()
    {
        for (int number = 1; number <= 11; number++)
            await _cast.Mona.CreateProjectAsync($"Project {number}", _cast.ArtId);

        WidgetProjects first = await ReadAsync(_cast.Mona);
        WidgetProjects all = await Service(_cast.Mona).GetAsync(new WidgetProjectsQuery { IsWhole = true }, Ct);

        Assert.Equal((10, 12), (first.Rows.Count, first.TotalCount));
        Assert.Equal((12, 12), (all.Rows.Count, all.TotalCount));
    }

    private Task<WidgetProjects> ReadAsync(TestWorkspace.Member reader, params long[] teamIds) =>
        Service(reader).GetAsync(new WidgetProjectsQuery { TeamIds = teamIds.Length == 0 ? null : [.. teamIds] }, Ct);

    private IWidgetProjectsService Service(TestWorkspace.Member reader) => _cast.Workspace.Server.Api<IWidgetProjectsService>(_cast.Workspace.Server.CreateSessionBrowser(reader.Id));

    private async Task<long> FinishingAsync(string name, DateOnly targetFinish)
    {
        long project = await _cast.Mona.CreateProjectAsync(name, _cast.ArtId);
        await _cast.Mona.Projects.SetDatesAsync(new ProjectDatesForm { ProjectId = project, TargetFinish = new DateUpdate(targetFinish) }, Ct);
        return project;
    }

    private Task PostAsync(long projectId, StatusUpdateValue value) =>
        _cast.Workspace.Server.Api<IStatusUpdateService>(_cast.Mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = projectId, Value = value, Title = "Week 1" }, Ct);
}
