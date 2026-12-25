using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>A Rule that other Rules start on one task more often after one change than it may run.</summary>
public sealed class RuleLoopTests(PostgresContainer postgres) : RuleFinishedTestsBase(postgres)
{
    private const string NAME = "Sketch";

    [Fact]
    public async Task Starts_past_the_limit_add_one_stopped_run_that_tells_the_task_and_the_rule_that_set_it_off()
    {
        (long rule, long task) = await LoopAsync(RuleRun.MAX_SET_OFF_BY_RULES + 2);

        RuleRunList read = await ReadAsync(Cast.Omar, rule);

        Assert.Equal([true, false, false, false, false, false], read.Runs.Select(run => run.IsStopped));
        RuleRunView stopped = read.Runs[0];
        Assert.Equal((task, NAME, "Flicker", RuleTriggerKind.StatusSet), (stopped.Task.Id, stopped.Task.Name, stopped.SetOffBy!.Name, stopped.Trigger));
        Assert.Empty(stopped.Actions);
        Assert.Equal(new RecentRuns(stopped.At, HasLastSkipped: false, read.Total) { IsLastStopped = true }, await RecentAsync(rule));
    }

    [Fact]
    public async Task As_many_starts_as_a_rule_may_have_stop_nothing()
    {
        (long rule, _) = await LoopAsync(RuleRun.MAX_SET_OFF_BY_RULES);

        Assert.All((await ReadAsync(Cast.Mona, rule)).Runs, run => Assert.False(run.IsStopped));
        Assert.False((await RecentAsync(rule))!.IsLastStopped);
    }

    [Fact]
    public async Task The_mark_for_a_stopped_run_goes_once_a_later_run_goes_through()
    {
        (long rule, long task) = await LoopAsync(RuleRun.MAX_SET_OFF_BY_RULES + 1);
        await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);
        await Rules.RunAsync();

        Assert.Equal([false, true], (await ReadAsync(Cast.Mona, rule)).Runs.Take(2).Select(run => run.IsStopped));
        Assert.False((await RecentAsync(rule))!.IsLastStopped);
    }

    [Fact]
    public async Task A_start_past_the_limit_that_misses_the_conditions_adds_nothing_and_one_that_passes_is_heard_of_live()
    {
        (long rule, long task) = await LoopAsync(RuleRun.MAX_SET_OFF_BY_RULES);
        await RenameAsync(task, "Other");
        await StartAgainAsync(rule, task);
        Assert.Equal(RuleRun.MAX_SET_OFF_BY_RULES, (await ReadAsync(Cast.Mona, rule)).Total);

        await RenameAsync(task, NAME);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Cast.Workspace.Server.ChangeFeed(Cast.Omar.Browser).WatchAsync(new LiveItem(LiveItemKind.RuleRuns, Cast.ProjectId), signal.SignalAsync);
        await signal.DrainAsync();
        await StartAgainAsync(rule, task);

        await signal.WaitAsync();
        Assert.True((await ReadAsync(Cast.Mona, rule)).Runs[0].IsStopped);
    }

    [Fact]
    public async Task A_stopped_run_hides_a_private_task_and_the_name_of_a_deleted_one_and_is_gone_after_30_days()
    {
        (long rule, long task) = await LoopAsync(RuleRun.MAX_SET_OFF_BY_RULES + 1);
        long secret = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = secret }, Ct);
        await Cast.Mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = task, ProjectId = Cast.ProjectId }, Ct);
        RuleRunView hidden = (await ReadAsync(Cast.Omar, rule)).Runs[0];
        Assert.Equal((RuleRunTask.PRIVATE, null, true), (hidden.Task, hidden.SetOffBy, hidden.IsStopped));

        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Mona.Browser).DeleteTaskAsync(task, Ct);
        RuleRunView deleted = (await ReadAsync(Cast.Mona, rule)).Runs[0];
        Assert.Equal((RuleRunTask.Deleted(task), true), (deleted.Task, deleted.IsStopped));

        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        await db.RuleRuns.Where(run => run.IsStopped).ExecuteUpdateAsync(setters => setters.SetProperty(run => run.At, run => run.At.AddDays(-RuleRun.DAYS_KEPT)), Ct);
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.All((await ReadAsync(Cast.Mona, rule)).Runs, run => Assert.False(run.IsStopped));
        await Cast.Workspace.Server.RunCheckAsync<OldRuleRunWorker>();
        Assert.False(await db.RuleRuns.AnyAsync(run => run.IsStopped, Ct));
    }

    /// <summary>Makes a Rule about tasks named <see cref="NAME" /> and adds one that another Rule completes <paramref name="times" /> times, starting the first each time.</summary>
    private async Task<(long RuleId, long TaskId)> LoopAsync(int times)
    {
        await Rules.MakeAsync(("Flicker", RuleCast.Added), Enumerable.Range(0, times).SelectMany(_ => new[] { RuleCast.Set(WorkStatus.Done), RuleCast.Set(WorkStatus.ToDo) }).ToArray());
        long rule = await Rules.MakeAsync(Cast.Mona, new RuleForm
        {
            Holder = RuleHolder.OfProject(Cast.ProjectId),
            Name = "File",
            Trigger = RuleCast.Gets(WorkStatus.Done),
            CanBeSetOffByRules = true,
            Conditions = new() { Conditions = [new() { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = [NAME] }] },
            Actions = [RuleCast.MoveTo(FinishedId)],
        });
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, NAME);
        await Rules.RunAsync();
        return (rule, task);
    }

    /// <summary>Has the Rule start on the task once more by the same Rule and after the same change as before, and lets it run.</summary>
    private async Task StartAgainAsync(long ruleId, long taskId)
    {
        await using (AsyncServiceScope scope = Cast.Workspace.Server.Services.CreateAsyncScope())
        {
            HasanaDbContext db = scope.ServiceProvider.GetRequiredService<HasanaDbContext>();
            Rule rule = await db.Rules.SingleAsync(item => item.Id == ruleId, Ct);
            RuleRun earlier = await db.RuleRuns.FirstAsync(run => run.RuleId == ruleId, Ct);
            RuleCause cause = new RuleCause(Maker.HASANA, [], earlier.CauseId).Through(earlier.SetOffByRuleId!.Value);
            await scope.ServiceProvider.GetRequiredService<IRuleQueue>().AddAsync([new RuleStart(taskId, rule)], cause, Ct);
            await db.SaveChangesAsync(Ct);
        }

        await Rules.RunAsync();
    }

    private Task RenameAsync(long taskId, string name) => Cast.Mona.Tasks.RenameTaskAsync(new TaskRenameForm { TaskId = taskId, Name = name }, Ct);

    private Task<RuleRunList> ReadAsync(TestWorkspace.Member reader, long ruleId) => Rules.Of(reader).GetRunsAsync(new RuleRunsQuery { RuleId = ruleId }, Ct);

    private async Task<RecentRuns?> RecentAsync(long ruleId) => (await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules.Single(rule => rule.Id == ruleId).Recent;
}
