using Hasana.Application.Comments;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Which Branches of a Rule a task takes, and what is kept of them.</summary>
public sealed class RuleBranchTests(PostgresContainer postgres) : RuleFinishedTestsBase(postgres)
{
    [Theory]
    [InlineData("Red poster", "Start|Red|Red poster")]
    [InlineData("Red blue banner", "Start|Red|Red other")]
    [InlineData("Blue poster", "Start|Blue")]
    [InlineData("Green poster", "Start|Other|Green")]
    [InlineData("Plain poster", "Start|Other")]
    public async Task A_task_takes_the_first_branch_that_matches_at_each_level_and_Otherwise_when_none_does(string name, string said)
    {
        long rule = await MakeAsync(
            [
                BranchCast.Named("Red", RuleCast.Say("Red")).With(BranchCast.Named("Poster", RuleCast.Say("Red poster")), BranchCast.Otherwise(RuleCast.Say("Red other"))),
                BranchCast.Named("Blue", RuleCast.Say("Blue")),
                BranchCast.Otherwise(RuleCast.Say("Other")).With(BranchCast.Named("Green", RuleCast.Say("Green"))),
            ], RuleCast.Say("Start"));

        await Cast.Mona.QuickAddAsync(Cast.ProjectId, name);
        await Rules.RunAsync();

        RuleRunView run = Assert.Single(await RunsAsync(rule));
        Assert.Equal(said.Split('|'), run.Actions.Select(action => action.Effect!.Value.Comment));
        Assert.Equal(name == "Plain poster", run.Route!.DidMatchNone);
    }

    [Fact]
    public async Task The_route_is_chosen_once_though_an_earlier_action_changes_what_a_branch_asks()
    {
        long rule = await MakeAsync(
            [BranchCast.When(Status(WorkStatus.InProgress), RuleCast.Set(WorkStatus.Done)), BranchCast.When(Status(WorkStatus.ToDo), RuleCast.MoveTo(FinishedId))], RuleCast.Set(WorkStatus.InProgress));

        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");

        Assert.Equal((WorkStatus.InProgress, "Finished"), await Rules.OutcomeAsync(task));
        Assert.Equal([RuleBranchKind.OtherwiseIf], Assert.Single(await RunsAsync(rule)).Route!.Taken.Select(step => step.Kind));
    }

    [Fact]
    public async Task A_task_for_which_there_is_nothing_to_do_leaves_no_run()
    {
        long rule = await MakeAsync([BranchCast.Named("Skip"), BranchCast.Named("Red", RuleCast.Set(WorkStatus.Done))]);

        long skipped = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Skip the red one");
        long unmatched = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        long red = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Red");

        Assert.Equal((WorkStatus.ToDo, null), await Rules.OutcomeAsync(skipped));
        Assert.Equal((WorkStatus.ToDo, null), await Rules.OutcomeAsync(unmatched));
        Assert.Equal([red], (await RunsAsync(rule)).Select(run => run.Task.Id));
    }

    [Fact]
    public async Task Only_if_comes_before_the_branches()
    {
        RuleForm form = FormOf([BranchCast.Named("Red", RuleCast.Say("Red")), BranchCast.Otherwise(RuleCast.Say("Other"))]);
        form.Conditions = BranchCast.Named("Poster").Conditions;
        long rule = await Rules.MakeAsync(Cast.Mona, form);

        await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Red banner");
        long poster = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Blue poster");
        await Rules.RunAsync();

        Assert.Equal([(poster, "Other")], (await RunsAsync(rule)).Select(run => (run.Task.Id, Assert.Single(run.Actions).Effect!.Value.Comment!)));
    }

    [Fact]
    public async Task A_refused_action_is_skipped_and_the_rest_of_the_route_goes_on()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long rule = await MakeAsync([BranchCast.Named("Red", RuleCast.MoveTo(doing), RuleCast.Say("Moved"))], RuleCast.Say("Start"));
        await Cast.Mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = Cast.ProjectId, SectionId = doing }, Ct);

        await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Red");

        Assert.Equal([null, Refusal.UnknownSection, null], await Rules.SkippedAsync(rule));
    }

    [Fact]
    public async Task A_run_that_was_interrupted_goes_on_without_choosing_again_or_repeating_what_is_done()
    {
        long rule = await MakeAsync(
            [
                BranchCast.When(Status(WorkStatus.ToDo), RuleCast.Set(WorkStatus.InProgress), RuleCast.MoveTo(FinishedId), RuleCast.Say("Filed")),
                BranchCast.Otherwise(RuleCast.Set(WorkStatus.Done)),
            ], RuleCast.Say("Start"));
        long task;
        using (FailingWrites.OfMoves(Cast))
        {
            task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
            await Rules.RunUntilFailedAsync(1);
        }

        Assert.Equal((WorkStatus.InProgress, "Finished"), await Rules.OutcomeAsync(task));
        RuleRunView run = Assert.Single(await RunsAsync(rule));
        Assert.Equal([1, 2, 3, 4], run.Actions.Select(action => action.Position));
        Assert.All(run.Actions, action => Assert.False(action.IsSkipped));
        IReadOnlyList<CommentView> comments = await Cast.Workspace.Server.Api<ICommentService>(Cast.Mona.Browser).GetCommentsAsync(task, Ct);
        Assert.Equal(["Start", "Filed"], comments.Select(comment => comment.BodyHtml.Trim().Replace("<p dir=\"ltr\">", string.Empty, StringComparison.Ordinal).Replace("</p>", string.Empty, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_run_keeps_its_route_after_the_rule_was_changed_and_tells_it_only_with_the_task()
    {
        long rule = await MakeAsync([BranchCast.Named("Red", RuleCast.Say("Red")).With(BranchCast.Named("Poster")), BranchCast.Otherwise(RuleCast.Say("Other"))]);
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Red banner");
        await Rules.RunAsync();
        RuleForm form = RuleForm.From(await RuleAsync(rule), RuleHolder.OfProject(Cast.ProjectId));
        (form.Branches, form.Actions) = ([], [RuleCast.Say("Always")]);
        await Rules.MakeAsync(Cast.Mona, form);

        RuleRunView run = Assert.Single(await RunsAsync(rule));

        RuleRouteStepView step = Assert.Single(run.Route!.Taken);
        Assert.Equal((RuleBranchKind.If, "Red", true), (step.Kind, Assert.Single(Assert.Single(step.Conditions!.Conditions).Values), run.Route.DidMatchNone));

        long secret = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = secret }, Ct);
        await Cast.Mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = task, ProjectId = Cast.ProjectId }, Ct);
        RuleRunView untold = Assert.Single((await Rules.Of(Cast.Omar).GetRunsAsync(new RuleRunsQuery { RuleId = rule }, Ct)).Runs);
        Assert.Null(untold.Route);
        Assert.Equal([1], untold.Actions.Select(action => action.Position));
    }

    [Fact]
    public async Task Branches_are_read_as_they_were_saved_and_a_duplicate_has_them_too()
    {
        long rule = await MakeAsync(
            [BranchCast.Named("Red", RuleCast.Say("Red")).With(BranchCast.Named("Poster", RuleCast.Say("Deep")), BranchCast.Otherwise()), BranchCast.Otherwise(RuleCast.Say("Other"))], RuleCast.Say("Start"));

        await Rules.Of(Cast.Mona).DuplicateRuleAsync(new DuplicateRuleForm { RuleId = rule, Name = "Copy" }, Ct);

        IReadOnlyList<RuleView> rules = (await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules;
        Assert.Equal(["Sort", "Copy"], rules.Select(item => item.Name));
        foreach (RuleView read in rules)
        {
            Assert.Equal(["Start"], read.Actions.Select(action => action.Comment));
            Assert.Equal([(1, false), (4, true)], read.Branches.Select(branch => (branch.Position, branch.IsOtherwise)));
            Assert.Equal([(2, "Deep"), (3, null)], read.Branches[0].Branches.Select(branch => (branch.Position, branch.Actions.Select(action => action.Comment).SingleOrDefault())));
            Assert.Equal("Poster", Assert.Single(Assert.Single(read.Branches[0].Branches[0].Conditions!.Conditions).Values));
        }
    }

    [Fact]
    public async Task More_levels_branches_or_actions_than_a_rule_may_have_are_refused()
    {
        RuleBranchForm three = BranchCast.Named("a").With(BranchCast.Named("b").With(BranchCast.Named("c", RuleCast.Say("Deep"))));
        await MakeAsync([three]);
        await MakeAsync([.. Enumerable.Range(0, 9).Select(index => BranchCast.Named($"Part {index}", RuleCast.Say("Hi"))), BranchCast.Otherwise(RuleCast.Say("Hi"))], [.. Enumerable.Repeat(RuleCast.Say("Hi"), 10)]);

        await RefusedAsync(Refusal.RuleBranchesTooDeep, [BranchCast.Named("z").With(three)]);
        await RefusedAsync(Refusal.TooManyRuleBranches, [.. Enumerable.Range(0, 10).Select(index => BranchCast.Named($"Part {index}")), BranchCast.Otherwise(RuleCast.Say("Hi"))]);
        await RefusedAsync(Refusal.TooManyRuleActions, [BranchCast.Named("a", [.. Enumerable.Repeat(RuleCast.Say("Hi"), 10)]), BranchCast.Otherwise([.. Enumerable.Repeat(RuleCast.Say("Hi"), 11)])]);
    }

    [Fact]
    public async Task A_branch_without_conditions_Otherwise_elsewhere_than_last_and_a_rule_that_does_nothing_are_refused()
    {
        RuleBranchForm[][] refused =
        [
            [new RuleBranchForm { Actions = [RuleCast.Say("Hi")] }],
            [BranchCast.When(new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is }, RuleCast.Say("Hi"))],
            [BranchCast.Otherwise(RuleCast.Say("Hi"))],
            [BranchCast.Named("a", RuleCast.Say("Hi")), BranchCast.Otherwise(), BranchCast.Named("b")],
            [BranchCast.Named("a"), BranchCast.Otherwise()],
        ];
        foreach (RuleBranchForm[] branches in refused)
            await RefusedAsync(Refusal.IncompleteRule, branches);

        long hidden = await Cast.Lina.CreateProjectAsync("Secret launch", (Cast.StudioId, ItemVisibility.Private));
        FilterCondition[] unknown =
        [
            new() { Field = FilterField.Project, Operator = FilterOperator.Is, Values = [$"{hidden}"] },
            new() { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [FilterValues.ME] },
        ];
        foreach (FilterCondition condition in unknown)
            await RefusedAsync(Refusal.InvalidFilter, [BranchCast.Named("a", RuleCast.Say("Hi")).With(BranchCast.When(condition))]);
    }

    private static FilterCondition Status(WorkStatus status) => new() { Field = FilterField.Status, Operator = FilterOperator.Is, Values = [status.ToString()] };

    private Task RefusedAsync(Refusal refusal, RuleBranchForm[] branches) => TestWorkspace.AssertRefusedAsync(refusal, () => MakeAsync(branches));

    /// <summary>Has Mona make the Rule Sort, started by a task added to the project.</summary>
    private Task<long> MakeAsync(RuleBranchForm[] branches, params RuleActionForm[] actions) => Rules.MakeAsync(Cast.Mona, FormOf(branches, actions));

    private RuleForm FormOf(RuleBranchForm[] branches, params RuleActionForm[] actions) =>
        new() { Holder = RuleHolder.OfProject(Cast.ProjectId), Name = "Sort", Trigger = RuleCast.Added, Actions = [.. actions], Branches = [.. branches] };

    private async Task<RuleView> RuleAsync(long ruleId) => (await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules.Single(rule => rule.Id == ruleId);

    private async Task<IReadOnlyList<RuleRunView>> RunsAsync(long ruleId) => (await Rules.Of(Cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = ruleId }, Ct)).Runs;
}
