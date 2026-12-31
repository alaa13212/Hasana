using Hasana.Application.Inbox;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>How a Rule completes a task whose list has missing items.</summary>
public sealed class RuleMissingItemsTests(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_rule_completes_a_task_or_Milestone_with_items_missing_and_whoever_assigned_it_hears_which(bool isMilestone)
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Mona.AssignAsync(task, Cast.Sami.Id);
        await Cast.Workspace.Server.Api<IExpectedDeliverableService>(Cast.Mona.Browser).SaveAsync(new ExpectedDeliverableForm { TaskId = task, Name = "Copy" }, Ct);
        await Cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = task, IsMilestone = isMilestone }, Ct);
        await Rules.MakeAsync(("Finish", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.Set(WorkStatus.Done));

        await Cast.Sami.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.InProgress }, Ct);
        await Rules.RunAsync();

        Assert.Equal(WorkStatus.Done, (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Status);
        InboxItemView told = Assert.Single(await Rules.InboxAsync(Cast.Mona, task), found => found.Item.Kind == NoticeKind.TaskCompleted).Item;
        Assert.EndsWith("completed \u2068Sketch\u2069 with \u2068Copy\u2069 missing", told.Text, StringComparison.Ordinal);
    }
}
