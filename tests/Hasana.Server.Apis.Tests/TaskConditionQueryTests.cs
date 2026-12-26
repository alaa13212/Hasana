using Hasana.Application.ActivityGrids;
using Hasana.Application.HomePages;
using Hasana.Application.Workload;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>That the screens over the work of a team ask about each task alone, never whether it is among all those of the workspace.</summary>
public sealed class TaskConditionQueryTests(PostgresContainer postgres) : QueryCountTestsBase(postgres)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_deadlines_of_a_team_ask_about_each_task_alone(bool isPast)
    {
        (TestWorkspace.Member mona, _) = await FillAsync();

        await AssertAskingAloneAsync(() => Api<IWidgetDeadlinesService>(mona).GetAsync(new WidgetDeadlinesQuery { IsPast = isPast }, Ct));
    }

    [Fact]
    public async Task The_recent_activity_of_a_team_asks_about_each_task_alone()
    {
        (TestWorkspace.Member mona, _) = await FillAsync();

        await AssertAskingAloneAsync(() => Api<IRecentActivityService>(mona).GetAsync(new RecentActivityQuery(), Ct));
    }

    [Fact]
    public async Task The_Workload_of_a_team_asks_about_each_task_alone()
    {
        (TestWorkspace.Member mona, long art) = await FillAsync();

        await AssertAskingAloneAsync(() => Api<IWorkloadService>(mona).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfTeam(art) }, Ct));
    }

    [Fact]
    public async Task The_Activity_grid_of_a_team_and_a_day_of_it_ask_about_each_task_alone()
    {
        (TestWorkspace.Member mona, long art) = await FillAsync();
        ActivityGridSubject subject = new(ActivityGridSubjectKind.Team, art);
        DateOnly today = (await Api<IActivityGridService>(mona).GetAsync(new ActivityGridQuery { Subject = subject }, Ct)).To;

        await AssertAskingAloneAsync(() => Api<IActivityGridService>(mona).GetAsync(new ActivityGridQuery { Subject = subject }, Ct));
        await AssertAskingAloneAsync(() => Api<IActivityGridService>(mona).GetDayAsync(new ActivityGridDayQuery { Subject = subject, Day = today }, Ct));
    }

    private async Task AssertAskingAloneAsync(Func<Task> call)
    {
        int sent = await Queries.OfAsync(call);

        Assert.NotEqual(0, sent);
        Assert.Empty(Queries.AskingAmongTasks());
    }

    /// <summary>Adds a team with Mona in it; answers her and its id.</summary>
    private async Task<(TestWorkspace.Member Mona, long ArtId)> FillAsync()
    {
        long art = await Workspace.CreateTeamAsync("Art");
        return (await Workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member)), art);
    }

    private TService Api<TService>(TestWorkspace.Member reader) where TService : class => Workspace.Server.Api<TService>(reader.Browser);
}
