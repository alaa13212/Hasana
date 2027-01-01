using Hasana.Application.Filtering;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.SavedSearches;
using Hasana.Application.Search;
using Hasana.Application.Views;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;

namespace Hasana.Server.Apis.Tests;

/// <summary>Conditions of the Rules of a project template that name Template roles.</summary>
public sealed class ProjectTemplateRoleConditionTests(PostgresContainer postgres) : ProjectTemplatePartsTestsBase(postgres)
{
    [Fact]
    public async Task A_project_gets_the_conditions_with_whoever_fills_their_roles()
    {
        await AddRuleAsync(Names(FilterField.Assignee, FilterValues.OfRole(DesignerId), $"{Cast.Dina.Id}"), Names(FilterField.AssigneeTeam, FilterValues.OfRole(CrewId), $"{AirId}"));
        Assert.Empty(Assert.Single((await Parts(Cast.Mona).GetRulesAsync(Template.Id, Ct)).Rules).Faults);

        ProjectFromTemplate made = await UseAsync(With(DesignerId, Cast.Dina), new TemplateRoleFill(CrewId, TeamId: Cast.ArtId));

        Assert.True(made.IsWhole);
        RuleView rule = Assert.Single(await RulesOfAsync(made.ProjectId));
        Assert.Equal((RuleHealth.Works, true), (rule.Health, rule.IsOn));
        Assert.Equal([[$"{Cast.Dina.Id}"], [$"{Cast.ArtId}", $"{AirId}"]], rule.Conditions!.Conditions.Select(condition => condition.Values));
    }

    [Fact]
    public async Task The_rule_of_the_new_project_runs_only_on_tasks_of_whoever_fills_the_role()
    {
        await AddRuleAsync(new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson }, Names(FilterField.Assignee, FilterValues.OfRole(DesignerId)));

        long made = (await UseAsync(With(DesignerId, Cast.Dina))).ProjectId;
        long theirs = await Cast.Mona.QuickAddAsync(made, "Banner");
        long other = await Cast.Mona.QuickAddAsync(made, "Poster");
        await Cast.Mona.AssignAsync(theirs, Cast.Dina.Id);
        await Cast.Mona.AssignAsync(other, Cast.Mona.Id);
        await Rules.RunAsync();

        Assert.Equal((WorkStatus.InProgress, WorkStatus.ToDo), (await StatusOfAsync(theirs), await StatusOfAsync(other)));
    }

    [Fact]
    public async Task The_branches_of_a_rule_ask_for_whoever_fills_their_roles()
    {
        RuleForm rule = RuleOf(("Start", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson }));
        rule.Branches = [BranchCast.When(Names(FilterField.Assignee, FilterValues.OfRole(DesignerId)), RuleCast.Set(WorkStatus.InProgress)), BranchCast.Otherwise(RuleCast.Set(WorkStatus.Done))];
        await Parts(Cast.Mona).SaveRuleAsync(new TemplateRuleForm { TemplateId = Template.Id, Rule = rule }, Ct);
        Assert.Equal(DesignerId, Assert.Single(Assert.Single((await Parts(Cast.Mona).GetRulesAsync(Template.Id, Ct)).Rules).Branches[0].Conditions!.Conditions[0].NamedRoleIds()));

        long made = (await UseAsync(With(DesignerId, Cast.Dina))).ProjectId;
        long skipped = (await UseAsync()).ProjectId;

        Assert.Equal([$"{Cast.Dina.Id}"], Assert.Single(await RulesOfAsync(made)).Branches[0].Conditions!.Conditions[0].Values);
        RuleView broken = Assert.Single(await RulesOfAsync(skipped));
        Assert.Equal((RuleHealth.Stops, RulePart.OfBranch(1).About(RuleThing.Role, DesignerId)), (broken.Health, Assert.Single(broken.Faults).Part));
        (long theirs, long other) = (await Cast.Mona.QuickAddAsync(made, "Banner"), await Cast.Mona.QuickAddAsync(made, "Poster"));
        await Cast.Mona.AssignAsync(theirs, Cast.Dina.Id);
        await Cast.Mona.AssignAsync(other, Cast.Mona.Id);
        await Rules.RunAsync();
        Assert.Equal((WorkStatus.InProgress, WorkStatus.Done), (await StatusOfAsync(theirs), await StatusOfAsync(other)));
    }

    [Fact]
    public async Task A_skipped_role_stops_the_rule_until_somebody_is_chosen_in_its_place()
    {
        await AddRuleAsync(Names(FilterField.Requester, FilterValues.OfRole(DesignerId)));

        ProjectFromTemplate made = await UseAsync();

        Assert.Equal(["Start"], made.RulesToFix);
        RuleView rule = await StoppedForAsync(made, (DesignerId, RuleFaultReason.NotFilled, "Designer"));
        long task = await Cast.Mona.QuickAddAsync(made.ProjectId, "Banner");
        await Rules.RunAsync();
        Assert.Equal(WorkStatus.ToDo, await StatusOfAsync(task));
        Assert.Null((await Rules.Of(Cast.Mona).CountMatchesAsync(new RuleMatchForm { Holder = RuleHolder.OfProject(made.ProjectId), Conditions = rule.Conditions }, Ct)).Count);

        RuleForm renamed = RuleForm.From(rule, RuleHolder.OfProject(made.ProjectId));
        renamed.Name = "Begin";
        await Rules.Of(Cast.Mona).SaveRuleAsync(renamed, Ct);
        rule = await StoppedForAsync(made, (DesignerId, RuleFaultReason.NotFilled, "Designer"));

        RuleForm mended = RuleForm.From(rule, RuleHolder.OfProject(made.ProjectId));
        mended.Conditions!.Conditions[0].Values = [$"{Cast.Mona.Id}"];
        await Rules.Of(Cast.Mona).SaveRuleAsync(mended, Ct);
        rule = Assert.Single(await RulesOfAsync(made.ProjectId));
        Assert.Equal((RuleHealth.Works, 0), (rule.Health, rule.Faults.Count));
    }

    [Fact]
    public async Task A_condition_on_nobody_names_no_role_and_works_in_the_project_made()
    {
        await AddRuleAsync(new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.Is, HasNone = true });

        ProjectFromTemplate made = await UseAsync();

        Assert.True(made.IsWhole);
        RuleView rule = Assert.Single(await RulesOfAsync(made.ProjectId));
        Assert.Equal((RuleHealth.Works, 0, false), (rule.Health, rule.Faults.Count, rule.Conditions!.Conditions[0].IsUnavailable));
        long task = await Cast.Mona.QuickAddAsync(made.ProjectId, "Banner");
        Assert.Equal(1, (await Rules.Of(Cast.Mona).CountMatchesAsync(new RuleMatchForm { Holder = RuleHolder.OfProject(made.ProjectId), Conditions = rule.Conditions }, Ct)).Count);
        await Rules.RunAsync();
        Assert.Equal(WorkStatus.InProgress, await StatusOfAsync(task));
    }

    [Theory]
    [InlineData(FilterOperator.Is)]
    [InlineData(FilterOperator.IsNot)]
    public async Task A_rule_stopped_by_a_skipped_role_is_mended_by_asking_for_nobody_instead(FilterOperator filterOperator)
    {
        await AddRuleAsync(Names(FilterField.Assignee, FilterValues.OfRole(DesignerId)));
        ProjectFromTemplate made = await UseAsync();
        RuleForm mended = RuleForm.From(await StoppedForAsync(made, (DesignerId, RuleFaultReason.NotFilled, "Designer")), RuleHolder.OfProject(made.ProjectId));

        FilterCondition condition = mended.Conditions!.Conditions[0];
        (condition.Operator, condition.Values, condition.HasNone) = (filterOperator, [], true);
        await Rules.Of(Cast.Mona).SaveRuleAsync(mended, Ct);

        RuleView rule = Assert.Single(await RulesOfAsync(made.ProjectId));
        Assert.Equal((RuleHealth.Works, 0), (rule.Health, rule.Faults.Count));
    }

    [Fact]
    public async Task A_role_filled_by_the_wrong_kind_stops_the_rule_and_says_why()
    {
        await AddRuleAsync(Names(FilterField.Assignee, FilterValues.OfRole(CrewId)), Names(FilterField.AssigneeTeam, FilterValues.OfRole(DesignerId)));

        ProjectFromTemplate made = await UseAsync(With(DesignerId, Cast.Dina), new TemplateRoleFill(CrewId, TeamId: AirId));

        Assert.Equal(["Start"], made.RulesToFix);
        await StoppedForAsync(made, (CrewId, RuleFaultReason.FilledByTeam, "Crew"), (DesignerId, RuleFaultReason.FilledByPerson, "Designer"));
    }

    [Fact]
    public async Task A_role_of_a_branch_that_a_team_filled_says_so()
    {
        RuleForm rule = RuleOf(("Start", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson }));
        rule.Branches = [BranchCast.When(Names(FilterField.Assignee, FilterValues.OfRole(CrewId)), RuleCast.Set(WorkStatus.InProgress)), BranchCast.Otherwise(RuleCast.Set(WorkStatus.Done))];
        await Parts(Cast.Mona).SaveRuleAsync(new TemplateRuleForm { TemplateId = Template.Id, Rule = rule }, Ct);

        ProjectFromTemplate made = await UseAsync(new TemplateRoleFill(CrewId, TeamId: AirId));

        RuleFault fault = Assert.Single(Assert.Single(await RulesOfAsync(made.ProjectId)).Faults);
        Assert.Equal((RulePart.OfBranch(1).About(RuleThing.Role, CrewId), RuleFaultReason.FilledByTeam), (fault.Part, fault.Reason));
    }

    [Fact]
    public async Task One_role_stops_only_the_conditions_that_cannot_take_who_fills_it()
    {
        await AddRuleAsync(Names(FilterField.Assignee, FilterValues.OfRole(CrewId)), Names(FilterField.AssigneeTeam, FilterValues.OfRole(CrewId)));

        ProjectFromTemplate made = await UseAsync(new TemplateRoleFill(CrewId, TeamId: AirId));

        RuleView rule = await StoppedForAsync(made, (CrewId, RuleFaultReason.FilledByTeam, "Crew"));
        Assert.Equal([$"{AirId}"], rule.Conditions!.Conditions[1].Values);
    }

    [Fact]
    public async Task Removing_a_role_marks_the_rules_whose_conditions_name_it()
    {
        await AddRuleAsync(Names(FilterField.Follower, FilterValues.OfRole(DesignerId)));
        ProjectTemplateForm form = ProjectTemplateForm.From(await Templates(Cast.Mona).GetTemplateAsync(Template.Id, Ct));
        form.Roles = [new TemplateRoleAnswer(CrewId, "Crew")];
        await Templates(Cast.Mona).ChangeTemplateAsync(form, Ct);

        RuleView rule = Assert.Single((await Parts(Cast.Mona).GetRulesAsync(Template.Id, Ct)).Rules);

        Assert.Equal(RuleHealth.Stops, rule.Health);
        RuleFault fault = Assert.Single(rule.Faults);
        Assert.Equal((RuleStepKind.Conditions, RuleThing.Role, DesignerId, RuleFaultReason.Removed), (fault.Part.Step, fault.Part.Thing, fault.Part.Id, fault.Reason));
        Assert.True(rule.Conditions!.Conditions[0].IsUnavailable);
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => AddRuleAsync(Names(FilterField.Assignee, FilterValues.OfRole(DesignerId))));
    }

    [Fact]
    public async Task Conditions_on_anything_but_a_person_or_team_take_no_role()
    {
        foreach (FilterField field in new[] { FilterField.Section, FilterField.Tag, FilterField.Status })
            await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => AddRuleAsync(Names(field, FilterValues.OfRole(DesignerId))));
    }

    [Fact]
    public async Task No_role_can_be_named_in_a_rule_of_a_project_a_filter_or_a_saved_view()
    {
        FilterGroup where = new() { Conditions = [Names(FilterField.Assignee, FilterValues.OfRole(DesignerId))] };
        HasanaSession server = Cast.Workspace.Server;
        RuleForm rule = RuleOf(("Start", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        (rule.Holder, rule.Conditions) = (RuleHolder.OfProject(Cast.ProjectId), where);
        ProjectTemplateForm template = ProjectTemplateForm.From(await Templates(Cast.Mona).GetTemplateAsync(Template.Id, Ct));
        template.Views = [new TemplateViewForm { Name = "Theirs", Settings = new SavedViewSettings { Where = where } }];

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => Rules.Of(Cast.Mona).SaveRuleAsync(rule, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => server.Api<ITaskFilterService>(Cast.Mona.Browser).MarkUnavailableAsync(where, Cast.ProjectId, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => server.Api<ISearchService>(Cast.Mona.Browser).NameAsync(new SearchNameForm { Where = where }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => Cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = Cast.ProjectId, Where = where }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => server.Api<ISavedSearchService>(Cast.Mona.Browser)
            .SaveSearchAsync(new NewSavedSearchForm { Name = "Theirs", Content = new SavedSearchContent { Where = where } }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => server.Api<ISavedViewService>(Cast.Mona.Browser)
            .CreateViewAsync(new NewViewForm { Target = new SavedViewTarget { Page = SavedViewPage.Project, ProjectId = Cast.ProjectId }, Name = "Theirs", Settings = new SavedViewSettings { Where = where } }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => Templates(Cast.Mona).ChangeTemplateAsync(template, Ct));
    }

    private static FilterCondition Names(FilterField field, params string[] values) => new() { Field = field, Operator = FilterOperator.Is, Values = [.. values] };

    /// <summary>Has Mona make a Rule in the template that starts each added task that passes <paramref name="conditions" />.</summary>
    private Task AddRuleAsync(params FilterCondition[] conditions) => AddRuleAsync(RuleCast.Added, conditions);

    /// <summary>As <see cref="AddRuleAsync(FilterCondition[])" />, for tasks <paramref name="trigger" /> is about.</summary>
    private Task AddRuleAsync(RuleTriggerForm trigger, params FilterCondition[] conditions)
    {
        RuleForm rule = RuleOf(("Start", trigger), RuleCast.Set(WorkStatus.InProgress));
        rule.Conditions = new FilterGroup { Conditions = [.. conditions] };
        return Parts(Cast.Mona).SaveRuleAsync(new TemplateRuleForm { TemplateId = Template.Id, Rule = rule }, Ct);
    }

    /// <summary>The only Rule of <paramref name="made" />, which is stopped for <paramref name="expected" /> in its conditions.</summary>
    private async Task<RuleView> StoppedForAsync(ProjectFromTemplate made, params (long RoleId, RuleFaultReason Reason, string? Name)[] expected)
    {
        RuleView rule = Assert.Single(await RulesOfAsync(made.ProjectId));
        Assert.Equal((RuleHealth.Stops, true), (rule.Health, rule.IsOn));
        Assert.All(rule.Faults, fault => Assert.Equal((RuleStepKind.Conditions, RuleThing.Role), (fault.Part.Step, fault.Part.Thing)));
        Assert.Equal(expected, rule.Faults.Select(fault => (fault.Part.Id, fault.Reason, fault.Name)));
        return rule;
    }

    private async Task<WorkStatus> StatusOfAsync(long taskId) => (await Cast.Mona.Tasks.GetTaskAsync(taskId, Ct)).Status;
}
