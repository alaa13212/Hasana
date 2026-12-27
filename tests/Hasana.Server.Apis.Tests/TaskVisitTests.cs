using Hasana.Application.Activity;
using Hasana.Application.Refusals;

namespace Hasana.Server.Apis.Tests;

/// <summary>What Hasana remembers of how much of a task's activity a person has seen.</summary>
public sealed class TaskVisitTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_visit_answers_the_one_before_and_never_goes_back_nor_beyond_now()
    {
        await using ArtCast cast = await ArtCast.StartAsync(await TestWorkspace.StartAloneAsync(postgres));
        long task = await cast.Mona.QuickAddAsync(await cast.Mona.CreateProjectAsync("Spring release", cast.ArtId), "Draw the hero");
        TestWorkspace.Member omar = await cast.Workspace.AddPersonToAsync("Omar", (cast.ArtId, Domain.Teams.TeamRole.Member));
        DateTimeOffset now = new(cast.Workspace.Server.Clock.GetUtcNow().Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, TimeSpan.Zero);

        Assert.Null(await VisitAsync(cast.Mona, null));
        Assert.Null(await VisitAsync(cast.Mona, now.AddHours(-1)));
        Assert.Equal(now.AddHours(-1), await VisitAsync(cast.Mona, null));
        Assert.Equal(now.AddHours(-1), await VisitAsync(cast.Mona, now.AddHours(-2)));
        Assert.Equal(now.AddHours(-1), await VisitAsync(cast.Mona, now.AddDays(1)));
        Assert.InRange((await VisitAsync(cast.Mona, now))!.Value, now, cast.Workspace.Server.Clock.GetUtcNow());
        Assert.Null(await VisitAsync(omar, now));

        async Task<DateTimeOffset?> VisitAsync(TestWorkspace.Member member, DateTimeOffset? seenUntil) =>
            (await cast.Workspace.Server.Api<ITaskVisitService>(member.Browser).VisitAsync(new TaskVisitForm { TaskId = task, SeenUntil = seenUntil }, Ct)).SeenUntil;
    }

    [Fact]
    public async Task A_task_out_of_sight_is_unknown()
    {
        await using ArtCast cast = await ArtCast.StartAsync(await TestWorkspace.StartAloneAsync(postgres));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask,
            () => cast.Workspace.Server.Api<ITaskVisitService>(cast.Mona.Browser).VisitAsync(new TaskVisitForm { TaskId = long.MaxValue }, Ct));
    }
}
