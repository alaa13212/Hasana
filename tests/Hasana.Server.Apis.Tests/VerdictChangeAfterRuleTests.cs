using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

public sealed class VerdictChangeAfterRuleTests(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    [Theory]
    [InlineData(WorkStatus.Done, Verdict.RequestChanges, WorkStatus.ChangesRequested)]
    [InlineData(WorkStatus.Done, Verdict.Comment, WorkStatus.InReview)]
    [InlineData(WorkStatus.ToDo, Verdict.Reject, WorkStatus.ReviewRejected)]
    public async Task A_status_a_Rule_set_leaves_the_verdict_open_to_change_and_follows_the_new_one(WorkStatus byRule, Verdict second, WorkStatus changed)
    {
        await Cast.Sami.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCompleteOnApproval = false }, Ct);
        await Rules.MakeAsync(("Close approved work", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.Set(byRule));
        long task = await AddAsync("Sketch the hero");
        await Cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = task, Deliverables = [new DeliverableForm { ReviewerIds = [Cast.Dina.Id] }] }, Ct);
        await GiveAsync(task, new VerdictForm { Verdict = Verdict.Approve });
        await Rules.RunAsync();
        Assert.Equal(byRule, (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Status);

        await GiveAsync(task, new VerdictForm { Verdict = second, Comment = "Redo the sky", IsChange = true });
        await Rules.RunAsync();

        Assert.Equal(changed, (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Status);
        DeliverableView seen = await SeenAsync(task);
        Assert.Equal((false, second == Verdict.Comment), (seen.IsOver, seen.CanAnswer));
    }

    private async Task<DeliverableView> SeenAsync(long task) => Assert.Single((await Cast.Dina.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables);

    private async Task GiveAsync(long task, VerdictForm form)
    {
        form.TaskId = task;
        form.DeliverableId = (await SeenAsync(task)).Id;
        form.Round = 1;
        await Cast.Dina.Reviews.GiveVerdictAsync(form, Ct);
    }
}
