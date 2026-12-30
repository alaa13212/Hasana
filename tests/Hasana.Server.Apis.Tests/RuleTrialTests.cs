using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What trying a Rule of a project on a task tells, and that it changes nothing.</summary>
public sealed class RuleTrialTests(PostgresContainer postgres) : RuleTestsBase(postgres)
{
    [Theory]
    [InlineData("Red poster", "Start|Red|Red poster")]
    [InlineData("Red blue banner", "Start|Red|Red other")]
    [InlineData("Blue poster", "Start|Blue")]
    [InlineData("Green poster", "Start|Other|Green")]
    [InlineData("Plain poster", "Start|Other")]
    public async Task The_branches_told_are_those_the_run_then_takes(string name, string said)
    {
        RuleForm form = FormOf(
            [
                BranchCast.Named("Red", RuleCast.Say("Red")).With(BranchCast.Named("Poster", RuleCast.Say("Red poster")), BranchCast.Otherwise(RuleCast.Say("Red other"))),
                BranchCast.Named("Blue", RuleCast.Say("Blue")),
                BranchCast.Otherwise(RuleCast.Say("Other")).With(BranchCast.Named("Green", RuleCast.Say("Green"))),
            ], RuleCast.Say("Start"));
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, name);

        RuleTrial trial = await TryAsync(task, form);

        Assert.Equal((RuleTrialOutcome.Passed, name == "Plain poster"), (trial.Outcome, trial.DidMatchNone));
        Assert.Equal(said.Split('|'), SaidBy(form, trial));
        form.Trigger = RuleCast.Gets(WorkStatus.InProgress);
        long rule = await Rules.MakeAsync(Cast.Mona, form);
        await Rules.StartAsync(task);
        RuleRunView run = Assert.Single((await Rules.Of(Cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = rule }, Ct)).Runs);
        Assert.Equal(said.Split('|'), run.Actions.Select(action => action.Effect!.Value.Comment));
    }

    [Fact]
    public async Task Trying_leaves_no_run_no_activity_no_notice_and_no_work_to_do()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Red poster");
        RuleForm form = FormOf([BranchCast.Named("Red", RuleCast.Set(WorkStatus.Done), RuleCast.AssignTo(Cast.Sami))], RuleCast.Say("Start"));
        form.RuleId = await Rules.MakeAsync(Cast.Mona, form);
        await Rules.RunAsync();
        (int, int, int, int, int, string) before = await StandingAsync();

        await TryAsync(task, form);
        form.Branches[0].Conditions = BranchCast.Named("Blue").Conditions;
        await TryAsync(task, form);

        Assert.Equal(before, await StandingAsync());
        Assert.Equal(WorkStatus.ToDo, (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Status);

        async Task<(int, int, int, int, int, string)> StandingAsync()
        {
            await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
            RuleView rule = Assert.Single((await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules);
            return (await db.RuleRuns.CountAsync(Ct), await db.TaskActivities.CountAsync(Ct), await db.InboxItems.CountAsync(Ct), await db.Jobs.CountAsync(Ct), rule.Version, FilterAddress.Write(rule.Branches[0].Conditions)!);
        }
    }

    [Fact]
    public async Task A_rule_without_branches_is_tried_on_its_own_conditions()
    {
        long poster = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        RuleForm form = FormOf([], RuleCast.Say("Start"));
        Assert.Equal(RuleTrialOutcome.Passed, (await TryAsync(poster, form)).Outcome);

        form.Conditions = BranchCast.Named("Poster").Conditions;
        RuleTrial passed = await TryAsync(poster, form);
        form.Conditions = BranchCast.Named("Banner").Conditions;

        Assert.Equal((RuleTrialOutcome.Passed, false), (passed.Outcome, passed.DidMatchNone));
        Assert.Equal(RuleTrialOutcome.NotPassed, (await TryAsync(poster, form)).Outcome);
    }

    [Fact]
    public async Task A_condition_that_is_unfinished_or_names_something_gone_in_any_branch_is_told_and_an_unfinished_action_is_not_minded()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Red poster");
        long doing = await Rules.AddSectionAsync("Doing");
        RuleBranchForm inDoing = BranchCast.When(new FilterCondition { Field = FilterField.Section, Operator = FilterOperator.Is, Values = [$"{doing}"] });
        RuleForm form = FormOf([BranchCast.Named("Red"), inDoing], new RuleActionForm());
        form.Trigger = new RuleTriggerForm();
        Assert.Equal([form.Branches[0].Id], (await TryAsync(task, form)).TakenIds);

        form.Branches.Add(new RuleBranchForm());
        Assert.Equal(RuleTrialOutcome.Unfinished, (await TryAsync(task, form)).Outcome);
        form.Branches[2] = BranchCast.When(new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is });
        Assert.Equal(RuleTrialOutcome.Unfinished, (await TryAsync(task, form)).Outcome);

        form.Branches.RemoveAt(2);
        await Cast.Mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = Cast.ProjectId, SectionId = doing }, Ct);
        Assert.Equal(RuleTrialOutcome.Gone, (await TryAsync(task, form)).Outcome);
    }

    [Fact]
    public async Task Only_tasks_the_rule_can_be_about_are_offered_open_ones_first_and_tried()
    {
        long project = await Cast.Mona.CreateProjectAsync("Autumn release", Cast.ArtId);
        long elsewhere = await Cast.Mona.QuickAddAsync(project, "Poster elsewhere");
        long open = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        long done = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster done");
        await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = done, Status = WorkStatus.Done }, Ct);
        long part = await Cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = open, Name = "Poster part" }, Ct);
        await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Banner");

        Assert.Equal([open, done], await OfferedAsync(false));
        Assert.Equal([part, open, done], await OfferedAsync(true));
        RuleForm form = FormOf([], RuleCast.Say("Start"));
        Assert.Equal(RuleTrialOutcome.NotAbout, (await TryAsync(part, form)).Outcome);
        Assert.Equal(RuleTrialOutcome.NotAbout, (await TryAsync(elsewhere, form)).Outcome);
        form.CanRunOnSubtasks = true;
        Assert.Equal(RuleTrialOutcome.Passed, (await TryAsync(part, form)).Outcome);

        async Task<IEnumerable<long>> OfferedAsync(bool canRunOnSubtasks) =>
            (await TrialsOf(Cast.Mona).FindTasksAsync(new RuleTaskQuery { Holder = RuleHolder.OfProject(Cast.ProjectId), CanRunOnSubtasks = canRunOnSubtasks, Text = "poster" }, Ct)).Select(task => task.Id);
    }

    [Fact]
    public async Task Who_may_not_change_the_rules_tries_none_and_a_task_out_of_sight_is_unknown()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        long hidden = await Cast.Lina.CreateProjectAsync("Secret launch", (Cast.StudioId, ItemVisibility.Private));
        long secret = await Cast.Lina.QuickAddAsync(hidden, "Secret poster");
        RuleForm form = FormOf([], RuleCast.Say("Start"));

        await TestWorkspace.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, () => TrialsOf(Cast.Omar).FindRouteAsync(new RuleTrialForm { TaskId = task, Rule = form }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, () => TrialsOf(Cast.Omar).FindTasksAsync(new RuleTaskQuery { Holder = form.Holder }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => TryAsync(secret, form));
        form.Branches = [BranchCast.Named("z").With(BranchCast.Named("a").With(BranchCast.Named("b").With(BranchCast.Named("c"))))];
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleBranchesTooDeep, () => TryAsync(task, form));
    }

    [Fact]
    public async Task A_person_tries_their_own_rule_on_the_tasks_of_their_My_Tasks_only()
    {
        long own = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Red poster");
        long others = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Red banner");
        RuleForm form = new() { Holder = RuleHolder.OfPerson(Cast.Mona.Id), Branches = [BranchCast.Named("Blue"), BranchCast.Named("Red")] };

        Assert.Equal([own], (await TrialsOf(Cast.Mona).FindTasksAsync(new RuleTaskQuery { Holder = form.Holder }, Ct)).Select(task => task.Id));
        Assert.Equal([form.Branches[1].Id], (await TryAsync(own, form)).TakenIds);
        Assert.Equal(RuleTrialOutcome.NotAbout, (await TryAsync(others, form)).Outcome);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRule, () => TrialsOf(Cast.Sami).FindTasksAsync(new RuleTaskQuery { Holder = form.Holder }, Ct));
    }

    [Fact]
    public async Task A_task_a_rule_gave_a_person_is_one_for_their_own_rules_only_once_other_rules_set_them_off()
    {
        await Rules.MakeAsync(("Give", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.AssignTo(Cast.Mona));
        long given = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Given by a rule");
        long takenBack = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Given by hand since");
        await Rules.StartAsync(given);
        await Rules.StartAsync(takenBack);
        await Cast.Mona.AssignAsync(takenBack, Cast.Sami.Id);
        await Cast.Sami.AssignAsync(takenBack, Cast.Mona.Id);
        RuleForm form = new() { Holder = RuleHolder.OfPerson(Cast.Mona.Id) };

        Assert.Equal(($"{takenBack}", 1, RuleTrialOutcome.NotAbout), await ReadAsync());
        form.CanBeSetOffByRules = true;
        Assert.Equal(($"{takenBack} {given}", 2, RuleTrialOutcome.Passed), await ReadAsync());

        async Task<(string Offered, int? Matches, RuleTrialOutcome OfGiven)> ReadAsync()
        {
            RuleTaskQuery query = new() { Holder = form.Holder, CanBeSetOffByRules = form.CanBeSetOffByRules };
            RuleMatchForm match = new() { Holder = form.Holder, CanBeSetOffByRules = form.CanBeSetOffByRules };
            return (string.Join(' ', (await TrialsOf(Cast.Mona).FindTasksAsync(query, Ct)).Select(task => task.Id)), (await Rules.Of(Cast.Mona).CountMatchesAsync(match, Ct)).Count, (await TryAsync(given, form)).Outcome);
        }
    }

    /// <summary>What the comments of the steps that <paramref name="trial" /> tells would run say, in order.</summary>
    private static IEnumerable<string?> SaidBy(RuleForm form, RuleTrial trial)
    {
        List<RuleActionForm> actions = [.. form.Actions];
        List<RuleBranchForm> set = form.Branches;
        foreach (Guid id in trial.TakenIds)
        {
            RuleBranchForm taken = set.Single(branch => branch.Id == id);
            actions.AddRange(taken.Actions);
            set = taken.Branches;
        }

        return actions.Select(action => action.Comment);
    }

    private IRuleTrialService TrialsOf(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IRuleTrialService>(member.Browser);

    private Task<RuleTrial> TryAsync(long taskId, RuleForm form) => TrialsOf(Cast.Mona).FindRouteAsync(new RuleTrialForm { TaskId = taskId, Rule = form }, Ct);

    private RuleForm FormOf(RuleBranchForm[] branches, params RuleActionForm[] actions) =>
        new() { Holder = RuleHolder.OfProject(Cast.ProjectId), Name = "Sort", Trigger = RuleCast.Added, Actions = [.. actions], Branches = [.. branches] };
}
