using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Who keeps and reads the Rules of a team's Intake, what they can hold and where their changes are told.</summary>
public sealed class IntakeRuleTests(PostgresContainer postgres) : RuleTestsBase(postgres)
{
    [Fact]
    public async Task The_lead_the_Dispatchers_and_those_above_keep_the_rules_and_everyone_reads_them()
    {
        foreach (TestWorkspace.Member keeper in new[] { Cast.Sami, Cast.Dina, Cast.Lina })
        {
            long made = await Rules.MakeAsync(keeper, Rules.InIntake(("Triage", RuleCast.Lands()), RuleCast.AssignTo(Cast.Mona)));
            await Rules.Of(keeper).SetOnAsync(new RuleSwitchForm { RuleId = made, IsOn = false }, Ct);
            Assert.True((await Rules.Of(keeper).GetIntakeRulesAsync(Cast.ArtId, Ct)).CanChange);
            await Rules.Of(keeper).DeleteRuleAsync(made, Ct);
        }

        long rule = await Rules.MakeInIntakeAsync(("Triage", RuleCast.Lands()), RuleCast.AssignTo(Cast.Mona));
        foreach (TestWorkspace.Member reader in new[] { Cast.Mona, Cast.Omar })
        {
            ProjectRules read = await Rules.Of(reader).GetIntakeRulesAsync(Cast.ArtId, Ct);
            Assert.Equal((Cast.ArtId, "Art", false), (read.Holder.TeamId, read.HolderName, read.CanChange));
            Assert.Equal((rule, "Triage", true), (Assert.Single(read.Rules).Id, read.Rules[0].Name, read.Rules[0].IsOn));
            await RefusedAsync(Refusal.RuleChangeNotAllowed, () => Rules.MakeAsync(reader, Rules.InIntake(("Mine", RuleCast.Lands()), RuleCast.AssignTo(Cast.Mona))));
            await RefusedAsync(Refusal.RuleChangeNotAllowed, () => Rules.Of(reader).SetOnAsync(new RuleSwitchForm { RuleId = rule, IsOn = false }, Ct));
            await RefusedAsync(Refusal.RuleChangeNotAllowed, () => Rules.Of(reader).DeleteRuleAsync(rule, Ct));
            await RefusedAsync(Refusal.RuleChangeNotAllowed, () => Rules.Of(reader).GetIntakeRuleChoicesAsync(Cast.ArtId, null, Ct));
        }

        await RefusedAsync(Refusal.UnknownTeam, () => Rules.Of(Cast.Dina).GetIntakeRulesAsync(TestWorkspace.UNKNOWN_ID, Ct));
        await RefusedAsync(Refusal.RuleChangeNotAllowed, () => Rules.MakeAsync(Cast.Dina, new RuleForm { Holder = RuleHolder.OfIntake(Cast.StudioId), Name = "Above", Trigger = RuleCast.Lands(), Actions = [RuleCast.AssignTo(Cast.Lina)] }));
    }

    [Fact]
    public async Task What_a_reader_may_not_read_is_left_out_of_the_rule_they_read()
    {
        long secret = await Cast.Sami.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        await Cast.Sami.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = secret, Name = "Codename", Kind = CustomFieldKind.Text }, Ct);
        await Cast.Sami.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = secret, Name = "Hush" }, Ct);
        RuleChoices choices = await Rules.Of(Cast.Sami).GetIntakeRuleChoicesAsync(Cast.ArtId, null, Ct);
        CustomFieldSummary codename = Assert.Single(choices.Fields);
        Assert.Equal("Secret launch", choices.FieldProjects[codename.Id]);
        RuleForm form = Rules.InIntake(("Quiet", RuleCast.Lands()), RuleCast.AddTo(secret), RuleCast.AnswerField(codename.Id, "Nadir"), RuleCast.AddTag(choices.Tags.Single(tag => tag.Name == "Hush").Id));
        form.Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.CustomField, CustomName = "Codename", CustomKind = CustomFieldKind.Text, Operator = FilterOperator.Contains, Values = ["Nadir"] }] };
        await Rules.MakeAsync(Cast.Sami, form);

        ProjectRules full = await Rules.Of(Cast.Sami).GetIntakeRulesAsync(Cast.ArtId, Ct);
        Assert.Equal(("Secret launch", "Codename", "Hush"), (Assert.Single(full.Choices.Projects).Name, Assert.Single(full.Choices.Fields).Name, Assert.Single(full.Choices.Tags).Name));
        ProjectRules read = await Rules.Of(Cast.Omar).GetIntakeRulesAsync(Cast.ArtId, Ct);

        Assert.Empty(read.Choices.Projects);
        Assert.Empty(read.Choices.Fields);
        Assert.Empty(read.Choices.Tags);
        FilterCondition condition = Assert.Single(Assert.Single(read.Rules).Conditions!.Conditions);
        Assert.Equal((true, null), (condition.IsHidden, condition.CustomName));
        Assert.Empty(condition.Values);
    }

    [Fact]
    public async Task Each_change_is_in_the_teams_change_list_and_in_no_project_history()
    {
        IProjectOverviewService overviews = Cast.Workspace.Server.Api<IProjectOverviewService>(Cast.Mona.Browser);
        int before = (await overviews.GetActivityAsync(Cast.ProjectId, Ct)).Count;
        RuleForm form = Rules.InIntake(("Triage", RuleCast.Lands()), RuleCast.AssignTo(Cast.Mona));
        form.RuleId = await Rules.MakeAsync(Cast.Dina, form);
        form.Version = (await Rules.Of(Cast.Dina).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules[0].Version;
        form.Name = "To Mona";
        await Rules.MakeAsync(Cast.Dina, form);
        await Rules.Of(Cast.Sami).SetOnAsync(new RuleSwitchForm { RuleId = form.RuleId.Value, IsOn = false }, Ct);
        await Rules.Of(Cast.Sami).DeleteRuleAsync(form.RuleId.Value, Ct);

        IReadOnlyList<PolicyChange> changes = (await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct)).Changes;

        Assert.All(changes, change => Assert.Equal(TeamPolicy.IntakeRules, change.Policy));
        Assert.Equal(
            [("To Mona off", "none", "Sami Nasser"), ("To Mona on", "To Mona off", "Sami Nasser"), ("Triage on", "To Mona on", "Dina Saleh"), ("none", "Triage on", "Dina Saleh")],
            changes.Select(change => (Told(change.From), Told(change.To), change.ChangedBy)));
        Assert.Equal(before, (await overviews.GetActivityAsync(Cast.ProjectId, Ct)).Count);
    }

    [Fact]
    public async Task An_Intake_and_a_project_each_have_only_their_own_steps()
    {
        foreach (RuleTriggerForm trigger in new[]
                 {
                     RuleCast.Added, RuleCast.MovedAnywhere, RuleCast.Gets(null), RuleCast.Comes(RuleDate.Due, RuleDay.ON_THE_DATE), new() { Kind = RuleTriggerKind.AssignedToPerson },
                     new() { Kind = RuleTriggerKind.LandedInIntake, Choice = RuleTriggerChoice.Chosen, TeamId = Cast.StudioId }, new() { Kind = RuleTriggerKind.DateChanged, Date = RuleDate.Due },
                 })
            await RefusedAsync(Refusal.RuleStepNotAllowed, () => Rules.MakeInIntakeAsync(("Refused", trigger), RuleCast.AssignTo(Cast.Mona)));

        foreach (RuleActionForm action in new[] { RuleCast.Set(WorkStatus.Rejected), RuleCast.SendTo(Cast.StudioId), RuleCast.RemoveFromProject(), RuleCast.AddSubtasks(new RuleNewTaskForm { Name = "Check" }) })
            await RefusedAsync(Refusal.RuleStepNotAllowed, () => Rules.MakeInIntakeAsync(("Refused", RuleCast.Lands()), action));

        await RefusedAsync(Refusal.RuleStepNotAllowed, () => Rules.MakeAsync(("Refused", RuleCast.Added), RuleCast.ForwardTo(Cast.StudioId)));
        await RefusedAsync(Refusal.RuleStepNotAllowed, () => Rules.MakeAsync(("Refused", RuleCast.Added), RuleCast.Ask("When?")));
        await RefusedAsync(Refusal.RuleStepNotAllowed, () => Rules.MakeAsync(("Refused", new RuleTriggerForm { Kind = RuleTriggerKind.TriageTargetPassed }), RuleCast.Set(WorkStatus.Done)));
        await RefusedAsync(Refusal.RuleStepNotAllowed, () => Rules.MakeAsync(("Refused", RuleCast.Lands(RuleTriggerChoice.ByForm)), RuleCast.Set(WorkStatus.Done)));
    }

    [Fact]
    public async Task A_rule_assigns_only_members_and_names_only_projects_of_its_team()
    {
        long other = await Cast.Lina.CreateProjectAsync("Showreel", Cast.StudioId);

        await RefusedAsync(Refusal.AssigneeNotInTeam, () => Rules.MakeInIntakeAsync(("Refused", RuleCast.Lands()), RuleCast.AssignTo(Cast.Lina)));
        await RefusedAsync(Refusal.RuleProjectOfOtherTeam, () => Rules.MakeInIntakeAsync(("Refused", RuleCast.Lands()), RuleCast.AddTo(other)));
        await RefusedAsync(Refusal.UnknownTeam, () => Rules.MakeInIntakeAsync(("Refused", RuleCast.Lands()), RuleCast.ForwardTo(TestWorkspace.UNKNOWN_ID)));
        await RefusedAsync(Refusal.IncompleteRule, () => Rules.MakeInIntakeAsync(("Refused", RuleCast.Lands()), RuleCast.Ask(" ")));
        RuleChoices choices = await Rules.Of(Cast.Dina).GetIntakeRuleChoicesAsync(Cast.ArtId, null, Ct);
        Assert.Equal(["Spring release"], choices.Projects.Select(project => project.Name));
        Assert.Equal(new[] { Cast.Sami.Id, Cast.Dina.Id, Cast.Mona.Id }.Order(), choices.Assignees.Select(assignee => assignee.PersonId).Order());
    }

    [Fact]
    public async Task An_Intake_has_at_most_fifty_rules_in_the_order_they_are_put()
    {
        for (int made = 0; made < Rule.MAX_PER_HOLDER; made++)
            await Rules.MakeInIntakeAsync(($"Rule {made}", RuleCast.Lands()), RuleCast.AssignTo(Cast.Mona));

        await RefusedAsync(Refusal.TooManyRules, () => Rules.MakeInIntakeAsync(("One more", RuleCast.Lands()), RuleCast.AssignTo(Cast.Mona)));
        ProjectRules rules = await Rules.Of(Cast.Dina).GetIntakeRulesAsync(Cast.ArtId, Ct);
        await Rules.Of(Cast.Dina).MoveRuleAsync(new MoveRuleForm { RuleId = rules.Rules[2].Id, Places = -2 }, Ct);
        Assert.Equal(["Rule 2", "Rule 0", "Rule 1"], (await Rules.Of(Cast.Dina).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules.Take(3).Select(rule => rule.Name));
    }

    [Fact]
    public async Task Two_rules_made_at_once_take_the_last_place_of_an_Intake_with_room_for_one()
    {
        for (int made = 0; made < 49; made++)
            await Rules.MakeInIntakeAsync(($"Rule {made}", RuleCast.Lands()), RuleCast.AssignTo(Cast.Mona));

        (Refusal? First, Refusal? Second) refused = await Cast.Workspace.Server.InTurnAsync($"SELECT 1 FROM teams WHERE id = {Cast.ArtId} FOR UPDATE", (
            () => Rules.MakeAsync(Cast.Dina, Rules.InIntake(("One", RuleCast.Lands()), RuleCast.AssignTo(Cast.Mona))),
            () => Rules.MakeAsync(Cast.Sami, Rules.InIntake(("Other", RuleCast.Lands()), RuleCast.AssignTo(Cast.Mona)))));

        Assert.Equal((null, Refusal.TooManyRules), refused);
        IReadOnlyList<RuleView> rules = (await Rules.Of(Cast.Dina).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules;
        Assert.Equal((50, "One"), (rules.Count, rules[^1].Name));
    }

    [Fact]
    public async Task Of_two_changes_of_one_version_made_at_once_the_later_is_refused()
    {
        await Rules.MakeInIntakeAsync(("Triage", RuleCast.Lands()), RuleCast.AssignTo(Cast.Mona));
        RuleView read = Assert.Single((await Rules.Of(Cast.Dina).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules);
        RuleForm mine = RuleForm.From(read, RuleHolder.OfIntake(Cast.ArtId));
        RuleForm theirs = RuleForm.From(read, RuleHolder.OfIntake(Cast.ArtId));
        (mine.Name, theirs.Name) = ("Mine", "Theirs");

        (Refusal? First, Refusal? Second) refused = await Cast.Workspace.Server.InTurnAsync($"SELECT 1 FROM teams WHERE id = {Cast.ArtId} FOR UPDATE", (
            () => Rules.MakeAsync(Cast.Dina, mine),
            () => Rules.MakeAsync(Cast.Sami, theirs)));

        Assert.Equal((null, Refusal.RuleSavedMeanwhile), refused);
        Assert.Equal("Mine", Assert.Single((await Rules.Of(Cast.Dina).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules).Name);
    }

    private static Task RefusedAsync(Refusal expected, Func<Task> call) => TestWorkspace.AssertRefusedAsync(expected, call);

    private static string Told(IReadOnlyList<string> value) => value.Count == 0 ? "none" : $"{value[0]} {(bool.Parse(value[1]) ? "on" : "off")}";
}
