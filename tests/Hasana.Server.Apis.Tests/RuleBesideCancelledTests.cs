using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>How a Rule completes a task whose review holds an approved deliverable beside others.</summary>
public sealed class RuleBesideCancelledTests(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    [Theory]
    [InlineData(null, true, WorkStatus.Done, null)]
    [InlineData(null, false, WorkStatus.InReview, Refusal.ReviewOrDecisionOpen)]
    [InlineData(Verdict.RequestChanges, false, WorkStatus.ChangesRequested, Refusal.ReviewOrDecisionOpen)]
    [InlineData(Verdict.Reject, false, WorkStatus.ReviewRejected, Refusal.RejectedWorkNotCompleted)]
    public async Task A_rule_completes_the_task_only_once_the_other_deliverable_is_cancelled(Verdict? verdict, bool isCancelled, WorkStatus expected, Refusal? skipped)
    {
        long shipped = await Rules.AddSectionAsync("Shipped");
        long rule = await Rules.MakeAsync(("Finish", RuleCast.MovedTo(shipped)), RuleCast.Set(WorkStatus.Done));
        long task = await AddAsync("Sketch the hero");
        DeliverableForm[] asked = [new() { Name = "Draft", ReviewerIds = [Cast.Dina.Id] }, new() { Name = "Video", ReviewerIds = [Cast.Dina.Id] }];
        await Cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = task, Deliverables = [.. asked] }, Ct);
        await GiveAsync(task, ("Draft", Verdict.Approve));
        if (verdict is { } given)
            await GiveAsync(task, ("Video", given));

        if (isCancelled)
            await Cast.Mona.Reviews.CancelRequestAsync(task, Ct);

        await Rules.MoveAsync(task, shipped);
        await Rules.RunAsync();

        Assert.Equal(expected, (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Status);
        Assert.Equal(skipped, Assert.Single(await Rules.SkippedAsync(rule)));
    }

    private async Task GiveAsync(long task, (string Name, Verdict Verdict) answer)
    {
        DeliverableView asked = (await Cast.Dina.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables.Single(deliverable => deliverable.Name == answer.Name);
        await Cast.Dina.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = asked.Id, Round = 1, Verdict = answer.Verdict, Comment = "Noted" }, Ct);
    }
}
