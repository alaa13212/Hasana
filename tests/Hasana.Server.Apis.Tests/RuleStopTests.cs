using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Rules that are deleted, switched off or changed after a change started them, before their run begins or in the middle of it.</summary>
public sealed class RuleStopTests(PostgresContainer postgres) : RuleFinishedTestsBase(postgres)
{
    [Theory]
    [InlineData(Act.Delete)]
    [InlineData(Act.SwitchOff)]
    [InlineData(Act.ChangeTrigger)]
    [InlineData(Act.CompleteProject)]
    public async Task A_rule_stopped_before_its_turn_comes_does_not_run(Act act)
    {
        await Rules.MakeAsync(("File it", RuleCast.Added), RuleCast.MoveTo(FinishedId));
        long rule = await Rules.MakeAsync(("Close", RuleCast.Added), RuleCast.Set(WorkStatus.Done));

        long task = await BreakOffAsync(() => DoAsync(act, rule));

        Assert.Equal(WorkStatus.ToDo, (await Rules.OutcomeAsync(task)).Status);
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.False(await db.RuleRuns.AnyAsync(run => run.RuleId == rule, Ct));
        Assert.False(await db.RuleProgress.AnyAsync(Ct));
    }

    [Theory]
    [InlineData(Act.SwitchOff, Refusal.RuleSwitchedOff)]
    [InlineData(Act.ChangeTrigger, Refusal.RuleChanged)]
    [InlineData(Act.ChangeActions, Refusal.RuleChanged)]
    [InlineData(Act.CompleteProject, Refusal.RuleProjectCompleted)]
    public async Task A_rule_stopped_in_the_middle_of_its_run_skips_the_rest_and_says_why(Act act, Refusal reason)
    {
        long rule = await MakeThreeAsync();

        long task = await BreakOffAsync(async () =>
        {
            Assert.Equal([null, Refusal.RuleActionNotReached, Refusal.RuleActionNotReached], await SkipsAsync(rule));
            await DoAsync(act, rule);
        });

        Assert.Equal((WorkStatus.InProgress, null), await Rules.OutcomeAsync(task));
        Assert.Equal([null, reason, reason], await SkipsAsync(rule));
    }

    [Fact]
    public async Task A_rule_deleted_in_the_middle_of_its_run_does_nothing_more_and_the_job_goes_on()
    {
        long rule = await MakeThreeAsync();
        await Rules.MakeAsync(("Next", RuleCast.Added), RuleCast.MoveTo(await Rules.AddSectionAsync("Later")));

        long task = await BreakOffAsync(() => DoAsync(Act.Delete, rule));

        Assert.Equal((WorkStatus.InProgress, "Later"), await Rules.OutcomeAsync(task));
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.False(await db.RuleRuns.AnyAsync(run => run.RuleId == rule, Ct));
    }

    private Task<long> MakeThreeAsync() => Rules.MakeAsync(("Close", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress), RuleCast.MoveTo(FinishedId), RuleCast.Set(WorkStatus.Done));

    /// <summary>Adds a task whose Rules break off at their first move, does <paramref name="meanwhile" />, and lets moves work again.</summary>
    private async Task<long> BreakOffAsync(Func<Task> meanwhile)
    {
        await using FailingWrites failing = await FailingWrites.OfMovesAsync(Cast);
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Rules.RunUntilFailedAsync(1);
        await meanwhile();
        return task;
    }

    private async Task DoAsync(Act act, long ruleId)
    {
        IRuleService rules = Rules.Of(Cast.Mona);
        switch (act)
        {
            case Act.Delete:
                await rules.DeleteRuleAsync(ruleId, Ct);
                break;
            case Act.SwitchOff:
                await rules.SetOnAsync(new RuleSwitchForm { RuleId = ruleId, IsOn = false }, Ct);
                break;
            case Act.CompleteProject:
                await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
                    await db.Projects.Where(project => project.Id == Cast.ProjectId).ExecuteUpdateAsync(setters => setters.SetProperty(project => project.CompletedAt, Cast.Workspace.Server.Clock.GetUtcNow()), Ct);
                break;
            default:
                RuleForm form = RuleForm.From((await rules.GetRulesAsync(Cast.ProjectId, Ct)).Rules.Single(rule => rule.Id == ruleId), RuleHolder.OfProject(Cast.ProjectId));
                if (act == Act.ChangeTrigger)
                    form.Trigger = RuleCast.Completed;
                else
                    form.Actions = [RuleCast.Set(WorkStatus.Done)];

                await rules.SaveRuleAsync(form, Ct);
                break;
        }
    }

    /// <summary>Why each action of the Rule's only run was skipped; null for one that was done.</summary>
    private async Task<IEnumerable<Refusal?>> SkipsAsync(long ruleId) =>
        Assert.Single((await Rules.Of(Cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = ruleId }, Ct)).Runs).Actions.Select(action => action.SkippedFor);

    /// <summary>What someone does to a Rule while a job that runs it waits.</summary>
    public enum Act
    {
        Delete,
        SwitchOff,
        ChangeTrigger,
        ChangeActions,
        CompleteProject,
    }
}
