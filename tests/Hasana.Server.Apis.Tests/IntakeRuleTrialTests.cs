using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>Whose rights count when a Rule of an Intake is tried: nothing the person or the Rule may not read tells in the answer.</summary>
public sealed class IntakeRuleTrialTests(PostgresContainer postgres) : RuleTestsBase(postgres)
{
    private readonly string _budget = $"Budget {postgres.NextUniqueId()}";

    [Fact]
    public async Task The_tasks_that_wait_are_offered_and_one_that_left_is_told()
    {
        long waiting = await Rules.LandAsync("Red poster");
        await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Red banner");
        RuleForm form = FormOf(BranchCast.Named("Red"));

        Assert.Equal([waiting], (await TrialsOf(Cast.Dina).FindTasksAsync(new RuleTaskQuery { Holder = form.Holder }, Ct)).Select(task => task.Id));
        Assert.Equal([form.Branches[0].Id], (await TryAsync(Cast.Dina, (waiting, form))).TakenIds);
        await Cast.Dina.AcceptAsync(waiting, Cast.Mona.Id);
        Assert.Equal(RuleTrialOutcome.NotAbout, (await TryAsync(Cast.Dina, (waiting, form))).Outcome);
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, () => TryAsync(Cast.Mona, (waiting, form)));
    }

    [Fact]
    public async Task A_private_field_asked_for_by_name_is_answered_as_one_that_does_not_exist()
    {
        long task = await LandSecretAsync("5000");

        RuleTrial hidden = await TryAsync(Cast.Dina, (task, FormOf(Asks(_budget))));
        RuleTrial unknown = await TryAsync(Cast.Dina, (task, FormOf(Asks("No such field"))));

        Assert.Equal(RuleTrialOutcome.Gone, hidden.Outcome);
        Assert.Equal((unknown.Outcome, unknown.DidMatchNone), (hidden.Outcome, hidden.DidMatchNone));
    }

    [Fact]
    public async Task The_value_of_a_private_field_does_not_tell_though_a_field_of_a_readable_project_has_its_name()
    {
        await AddFieldAsync(Cast.Mona, Cast.ProjectId);
        long filled = await LandSecretAsync("5000");
        long empty = await LandSecretAsync(null);

        foreach (long task in new[] { filled, empty })
        {
            RuleTrial trial = await TryAsync(Cast.Dina, (task, FormOf(Asks(_budget))));
            Assert.Equal((RuleTrialOutcome.Passed, true), (trial.Outcome, trial.DidMatchNone));
        }
    }

    [Fact]
    public async Task Who_reads_more_than_the_rule_is_told_what_the_rule_would_do()
    {
        await AddFieldAsync(Cast.Mona, Cast.ProjectId);
        long task = await LandSecretAsync("5000");
        RuleForm form = FormOf(Asks(_budget, RuleCast.Say("Priced")), BranchCast.Otherwise(RuleCast.Say("Unpriced")));

        RuleTrial trial = await TryAsync(Cast.Lina, (task, form));

        Assert.Equal([form.Branches[1].Id], trial.TakenIds);
        (form.Name, form.Trigger) = ("Asks", RuleCast.Lands());
        long rule = await Rules.MakeAsync(Cast.Lina, form);
        await Cast.Dina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, TeamId = Cast.StudioId }, Ct);
        await Cast.Lina.AssignTeamAsync(task, Cast.ArtId);
        await Rules.RunAsync();
        RuleRunView run = Assert.Single((await Rules.Of(Cast.Lina).GetRunsAsync(new RuleRunsQuery { RuleId = rule }, Ct)).Runs);
        Assert.Equal("Unpriced", Assert.Single(run.Actions).Effect!.Value.Comment);
    }

    [Fact]
    public async Task A_rule_with_a_hidden_condition_is_not_tried_for_who_may_not_know_it()
    {
        long task = await LandSecretAsync("5000");
        RuleForm form = FormOf(Asks(_budget, RuleCast.Say("Priced")), BranchCast.Otherwise(RuleCast.Say("Unpriced")));
        (form.Name, form.Trigger) = ("Asks", RuleCast.Lands());
        await Rules.MakeAsync(Cast.Lina, form);
        RuleForm opened = RuleForm.From(Assert.Single((await Rules.Of(Cast.Dina).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules), form.Holder);
        Assert.Null(opened.Branches[0].Conditions!.Conditions[0].CustomName);

        RuleTrial trial = await TryAsync(Cast.Dina, (task, opened));

        Assert.Equal(RuleTrialOutcome.Hidden, trial.Outcome);
        Assert.Empty(trial.TakenIds);
    }

    private RuleBranchForm Asks(string fieldName, params RuleActionForm[] actions) =>
        BranchCast.When(new FilterCondition { Field = FilterField.CustomField, CustomName = fieldName, CustomKind = CustomFieldKind.Text, Operator = FilterOperator.IsNotEmpty }, actions);

    private RuleForm FormOf(params RuleBranchForm[] branches) => new() { Holder = RuleHolder.OfIntake(Cast.ArtId), Branches = [.. branches] };

    private Task<long> AddFieldAsync(TestWorkspace.Member member, long projectId) =>
        member.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = projectId, Name = _budget, Kind = CustomFieldKind.Text }, Ct);

    /// <summary>Has Lina send a task of a Private project of Studio, with <paramref name="budget" /> in its Custom field, to the Intake of Art.</summary>
    private async Task<long> LandSecretAsync(string? budget)
    {
        long project = await Cast.Lina.CreateProjectAsync("Secret launch", (Cast.StudioId, ItemVisibility.Private));
        long field = await AddFieldAsync(Cast.Lina, project);
        long task = await Cast.Lina.QuickAddAsync(project, "Poster");
        if (budget is not null)
            await Cast.Lina.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = task, FieldId = field, Text = budget }, Ct);

        await Cast.Lina.AssignTeamAsync(task, Cast.ArtId);
        return task;
    }

    private IRuleTrialService TrialsOf(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IRuleTrialService>(member.Browser);

    private Task<RuleTrial> TryAsync(TestWorkspace.Member member, (long TaskId, RuleForm Rule) tried) => TrialsOf(member).FindRouteAsync(new RuleTrialForm { TaskId = tried.TaskId, Rule = tried.Rule }, Ct);
}
