using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>What runs a Rule that waits for everything expected of a task to be delivered.</summary>
public sealed class RuleExpectedTriggerTests(PostgresContainer postgres) : RuleStartTestsBase(postgres)
{
    private static RuleTriggerForm Delivered => new() { Kind = RuleTriggerKind.ExpectedDelivered };

    [Fact]
    public async Task The_rule_runs_once_when_the_last_item_is_delivered_and_again_only_after_something_was_missing()
    {
        await MakeAsync("Hand on", Delivered);
        long hero = await ExpectAsync("Hero");
        long copy = await ExpectAsync("Copy");
        Assert.Empty(await Rules.TakeWaitingAsync());

        await HandOverAsync(hero);
        Assert.Empty(await Rules.TakeWaitingAsync());

        await HandOverAsync(copy);
        Assert.Equal(["Hand on"], await Rules.TakeWaitingAsync());

        await Expected(Cast.Dina).TakeBackAsync(KeyOf(copy), Ct);
        Assert.Empty(await Rules.TakeWaitingAsync());

        await HandOverAsync(copy);
        Assert.Equal(["Hand on"], await Rules.TakeWaitingAsync());

        long sizes = await ExpectAsync("Sizes");
        Assert.Empty(await Rules.TakeWaitingAsync());

        await HandOverAsync(sizes);
        Assert.Equal(["Hand on"], await Rules.TakeWaitingAsync());
    }

    [Fact]
    public async Task The_rule_runs_when_an_approval_delivers_the_last_item()
    {
        await MakeAsync("Hand on", Delivered);
        long hero = await ExpectAsync("Hero", ExpectedApprover.Person(Cast.Sami.Id));

        await Cast.Dina.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = SketchId, Deliverables = [new DeliverableForm { ExpectedId = hero, ReviewerIds = [Cast.Sami.Id] }] }, Ct);
        Assert.Empty(await Rules.TakeWaitingAsync());

        DeliverableView asked = (await ReadAsync()).Review!.Deliverables.Single();
        await Cast.Sami.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = SketchId, DeliverableId = asked.Id, Round = 1, Revision = asked.Rounds[^1].Revision, Verdict = Verdict.Approve }, Ct);

        Assert.Equal(["Hand on"], await Rules.TakeWaitingAsync());
    }

    [Fact]
    public async Task A_Rule_that_gives_the_task_to_the_reviewer_of_an_item_leaves_the_review_to_somebody_else()
    {
        await Rules.MakeAsync(("Give", RuleCast.Gets(WorkStatus.InReview)), RuleCast.AssignTo(Cast.Sami));
        long hero = await ExpectAsync("Hero", ExpectedApprover.Person(Cast.Sami.Id));
        await Cast.Dina.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = SketchId, Deliverables = [new DeliverableForm { ExpectedId = hero, ReviewerIds = [Cast.Sami.Id] }] }, Ct);

        await Rules.RunAsync();

        TaskDetail given = await ReadAsync();
        DeliverableView asked = Assert.Single(given.Review!.Deliverables);
        Assert.Equal((Cast.Sami.Id, true), (given.Assignee!.Id, asked.IsStalled));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotApprover, () => Cast.Sami.Reviews.GiveVerdictAsync(
            new VerdictForm { TaskId = SketchId, DeliverableId = asked.Id, Round = 1, Revision = asked.Rounds[^1].Revision, Verdict = Verdict.Approve }, Ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Doing_without_the_last_missing_item_runs_the_rule_when_another_was_delivered(bool isRemoved)
    {
        await MakeAsync("Hand on", Delivered);
        long hero = await ExpectAsync("Hero");
        long copy = await ExpectAsync("Copy");
        await HandOverAsync(hero);

        await DoWithoutAsync(copy, isRemoved);

        Assert.Equal(["Hand on"], await Rules.TakeWaitingAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_list_nothing_of_which_was_delivered_never_runs_the_rule(bool isRemoved)
    {
        await MakeAsync("Hand on", Delivered);
        long hero = await ExpectAsync("Hero");

        await DoWithoutAsync(hero, isRemoved);

        Assert.Empty(await Rules.TakeWaitingAsync());
    }

    [Fact]
    public Task Only_a_rule_of_a_project_waits_for_it() =>
        TestWorkspace.AssertRefusedAsync(Refusal.RuleStepNotAllowed, () => Rules.MakeInIntakeAsync(("Hand on", Delivered), RuleCast.Say("All there")));

    private protected override async Task<long> AddSketchAsync()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Mona.AssignAsync(task, Cast.Dina.Id);
        return task;
    }

    private static IExpectedDeliverableService Expected(TestWorkspace.Member member) => member.Server.Api<IExpectedDeliverableService>(member.Browser);

    private ExpectedDeliverableKey KeyOf(long id) => new(SketchId, id);

    private Task<TaskDetail> ReadAsync() => Cast.Mona.Tasks.GetTaskAsync(SketchId, Ct);

    private async Task<long> ExpectAsync(string name, ExpectedApprover? approver = null)
    {
        await Expected(Cast.Mona).SaveAsync(new ExpectedDeliverableForm { TaskId = SketchId, Name = name, Approver = approver }, Ct);
        return (await ReadAsync()).Expected.Items[^1].Id;
    }

    private Task HandOverAsync(long id) => Expected(Cast.Dina).HandOverAsync(new HandOverForm(KeyOf(id)), Ct);

    private Task DoWithoutAsync(long id, bool isRemoved) =>
        isRemoved ? Expected(Cast.Mona).RemoveAsync(KeyOf(id), Ct) : Expected(Cast.Dina).MarkNotNeededAsync(new NotNeededForm { Expected = KeyOf(id), Reason = "Done elsewhere" }, Ct);
}
