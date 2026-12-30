using Hasana.Application.Filtering;
using Hasana.Application.Forms;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Forms;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>What projects made from a template get of its Forms, Rules and Task templates, and what a project saved as one gives it.</summary>
public sealed class ProjectTemplateCarryTests(PostgresContainer postgres) : ProjectTemplatePartsTestsBase(postgres)
{
    [Fact]
    public async Task Rules_are_on_at_once_name_the_projects_own_things_and_whoever_filled_their_roles()
    {
        await AddRuleAsync(("Hand over", RuleCast.MovedTo(BuildId)), ToRole(DesignerId), new RuleActionForm { Kind = RuleActionKind.AddFollowers, FollowerRoleIds = [CrewId] },
            RuleCast.PickOption(Template.Fields[0].Id!.Value, (await OptionsAsync())[1].Id), RuleCast.AddTag(Template.Tags[0].Id));
        await AddRuleAsync(("Asleep", RuleCast.Added), RuleCast.Set(WorkStatus.Done));
        long asleep = (await Parts(Cast.Mona).GetRulesAsync(Template.Id, Ct)).Rules[1].Id;
        await Parts(Cast.Mona).SwitchPartAsync(new TemplatePartSwitchForm { PartId = asleep }, Ct);

        ProjectFromTemplate made = await UseAsync(With(DesignerId, Cast.Dina), With(CrewId, Cast.Omar));

        Assert.True(made.IsWhole);
        (long buildId, CustomFieldSummary risk) = await SetupOfAsync(made.ProjectId);
        IReadOnlyList<RuleView> rules = await RulesOfAsync(made.ProjectId);
        Assert.Equal([("Hand over", true), ("Asleep", false)], rules.Select(rule => (rule.Name, rule.IsOn)));
        Assert.Empty(rules[0].Faults);
        long task = await Cast.Mona.QuickAddAsync(made.ProjectId, "Banner");
        await Cast.Mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = task, ProjectId = made.ProjectId, SectionId = buildId }, Ct);
        await Rules.RunAsync();
        TaskDetail moved = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal("Dina Saleh", moved.Assignee?.Name);
        Assert.Contains(moved.Followers, follower => follower.Id == Cast.Omar.Id);
        Assert.Equal(["Urgent"], moved.Tags.Select(tag => tag.Name));
        Assert.Equal(risk.Options.Single(option => option.Name == "High").Id, moved.Fields.Single(field => field.FieldId == risk.Id).OptionId);
    }

    [Fact]
    public async Task A_rule_whose_role_was_skipped_skips_that_action_and_says_which_role_is_missing()
    {
        await AddRuleAsync(("Hand over", RuleCast.Added), ToRole(DesignerId), RuleCast.Set(WorkStatus.InProgress));

        ProjectFromTemplate made = await UseAsync();

        Assert.Equal(["Hand over"], made.RulesToFix);
        RuleView rule = Assert.Single(await RulesOfAsync(made.ProjectId));
        Assert.Equal((RuleHealth.SkipsActions, true), (rule.Health, rule.IsOn));
        RuleFault fault = Assert.Single(rule.Faults);
        Assert.Equal((RuleThing.Role, DesignerId, RuleFaultReason.NotFilled, "Designer"), (fault.Part.Thing, fault.Part.Id, fault.Reason, fault.Name));
        long task = await Cast.Mona.QuickAddAsync(made.ProjectId, "Banner");
        await Rules.RunAsync();
        TaskDetail added = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal((null, WorkStatus.InProgress), (added.Assignee, added.Status));

        RuleForm mended = RuleForm.From(rule, RuleHolder.OfProject(made.ProjectId));
        mended.Actions[0].RoleId = null;
        mended.Actions[0].PersonId = Cast.Dina.Id;
        await Rules.Of(Cast.Mona).SaveRuleAsync(mended, Ct);
        Assert.Empty(Assert.Single(await RulesOfAsync(made.ProjectId)).Faults);
    }

    [Fact]
    public async Task A_role_a_team_fills_cannot_follow_and_the_rule_says_that_is_why()
    {
        await AddRuleAsync(("Keep posted", RuleCast.Added), new RuleActionForm { Kind = RuleActionKind.AddFollowers, FollowerRoleIds = [DesignerId, CrewId] });

        ProjectFromTemplate made = await UseAsync(new TemplateRoleFill(CrewId, TeamId: AirId));

        Assert.Equal(["Keep posted"], made.RulesToFix);
        RuleView rule = Assert.Single(await RulesOfAsync(made.ProjectId));
        Assert.Equal([(DesignerId, RuleFaultReason.NotFilled, "Designer"), (CrewId, RuleFaultReason.TeamCannotFollow, "Crew")],
            rule.Faults.Select(fault => (fault.Part.Id, fault.Reason, fault.Name)).OrderBy(fault => fault.Reason));
    }

    [Fact]
    public async Task A_missing_role_is_called_what_it_was_when_each_project_was_made()
    {
        await AddRuleAsync(("Hand over", RuleCast.Added), ToRole(DesignerId));
        long before = (await UseAsync()).ProjectId;
        ProjectTemplateForm form = ProjectTemplateForm.From(await Templates(Cast.Mona).GetTemplateAsync(Template.Id, Ct));
        form.Roles = [new TemplateRoleAnswer(DesignerId, "Artist"), new TemplateRoleAnswer(CrewId, "Crew")];
        await Templates(Cast.Mona).ChangeTemplateAsync(form, Ct);
        long after = (await UseAsync()).ProjectId;

        Assert.Equal("Designer", Assert.Single(Assert.Single(await RulesOfAsync(before)).Faults).Name);
        Assert.Equal("Artist", Assert.Single(Assert.Single(await RulesOfAsync(after)).Faults).Name);
    }

    [Fact]
    public async Task A_rule_that_waits_for_a_skipped_role_stops_and_one_for_a_team_waits_for_the_team()
    {
        await AddRuleAsync(("Greet", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson, Choice = RuleTriggerChoice.Chosen, RoleId = CrewId }), RuleCast.Say("Welcome"));

        long skipped = (await UseAsync()).ProjectId;
        long filled = (await UseAsync(new TemplateRoleFill(CrewId, TeamId: Cast.ArtId))).ProjectId;
        long byPerson = (await UseAsync(With(CrewId, Cast.Dina))).ProjectId;

        Assert.Equal(RuleHealth.Stops, Assert.Single(await RulesOfAsync(skipped)).Health);
        RuleTrigger trigger = Assert.Single(await RulesOfAsync(filled)).Trigger;
        Assert.Equal((RuleTriggerKind.AssignedToTeam, (long?)Cast.ArtId, (long?)null), (trigger.Kind, trigger.TeamId, trigger.RoleId));
        trigger = Assert.Single(await RulesOfAsync(byPerson)).Trigger;
        Assert.Equal((RuleTriggerKind.AssignedToPerson, (long?)Cast.Dina.Id), (trigger.Kind, trigger.PersonId));
    }

    [Fact]
    public async Task Rules_made_from_a_template_warn_before_what_they_name_is_removed_and_need_fixing_after()
    {
        await AddRuleAsync(("Into Build", RuleCast.Added), RuleCast.MoveTo(BuildId));
        long made = (await UseAsync()).ProjectId;
        long buildId = (await SetupOfAsync(made)).BuildId;
        long ruleId = Assert.Single(await RulesOfAsync(made)).Id;

        RulesAndFormsInUse users = await Cast.Workspace.Server.Api<IRuleUseService>(Cast.Mona.Browser).FindRulesAndFormsUsingAsync(RuleUseQuery.Of(RuleThing.Section, buildId).In(made), Ct);
        await Cast.Mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = made, SectionId = buildId }, Ct);
        await Rules.RunAsync();

        Assert.Equal([ruleId], users.Rules.Select(rule => rule.Id));
        RuleView rule = Assert.Single(await RulesOfAsync(made));
        Assert.Equal((RuleHealth.SkipsActions, "Build"), (rule.Health, Assert.Single(rule.Faults).Name));
    }

    [Fact]
    public async Task Making_the_project_sets_no_rule_off_and_writes_nothing_but_its_making_in_the_activity()
    {
        await AddRuleAsync(("Say so", RuleCast.Added), RuleCast.Say("Hello"));
        await AddRuleAsync(("Someone", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson }), RuleCast.Set(WorkStatus.Done));
        await AddFormAsync("Requests");
        await AddTaskTemplateAsync("Launch", form => form.Tasks[0].Assignee = TemplateAssignee.USER);
        long bare = await Cast.Mona.CreateProjectAsync("Bare", Cast.ArtId);

        long made = (await UseAsync(With(DesignerId, Cast.Dina))).ProjectId;
        await Rules.RunAsync();

        Assert.All(await RulesOfAsync(made), rule => Assert.Null(rule.Recent));
        Assert.Equal((await Overviews.GetActivityAsync(bare, Ct)).Select(line => line.Kind), (await Overviews.GetActivityAsync(made, Ct)).Select(line => line.Kind));
    }

    [Fact]
    public async Task Forms_arrive_closed_with_a_link_of_their_own_and_whole()
    {
        IReadOnlyList<CustomFieldOptionSummary> options = await OptionsAsync();
        long partId = await AddFormAsync("Requests", content =>
        {
            content.SectionId = BuildId;
            FormQuestionForm risk = FormCast.Choice((FormQuestionKind.SingleChoice, "How risky?"), "Low", "High");
            risk.CustomFieldId = Template.Fields[0].Id;
            risk.Fills = FormAnswerPlace.CustomField;
            risk.Options = risk.Options.Zip(options, (option, own) => option with { FieldOptionId = own.Id }).ToList();
            FormQuestionForm rush = FormCast.Choice((FormQuestionKind.SingleChoice, "Rush?"), "Yes", "No");
            rush.Options = [rush.Options[0] with { TagId = Template.Tags[0].Id }, rush.Options[1]];
            content.Questions.AddRange([risk, rush]);
        });
        await Parts(Cast.Mona).SwitchPartAsync(new TemplatePartSwitchForm { PartId = partId, IsOn = true }, Ct);

        long first = (await UseAsync()).ProjectId;
        long second = (await UseAsync()).ProjectId;

        (long buildId, CustomFieldSummary risky) = await SetupOfAsync(first);
        FormSummary summary = Assert.Single((await Forms.Of(Cast.Dina).GetFormsAsync(first, Ct)).Forms);
        FormBuilderView form = await Forms.Of(Cast.Dina).GetFormAsync(summary.Id, Ct);
        Assert.Equal(("Requests", FormAudience.Nobody, true, (long?)buildId), (form.Name, form.Audience, form.IsOffered, form.SectionId));
        Assert.NotEqual(form.LinkKey, Assert.Single((await Forms.Of(Cast.Dina).GetFormsAsync(second, Ct)).Forms).LinkKey);
        Assert.Equal(risky.Id, form.Questions.Single(question => question.Label == "How risky?").CustomFieldId);
        Assert.Equal("Urgent", form.Places.Tags.Single(tag => tag.Id == form.Questions.Single(question => question.Label == "Rush?").Options[0].TagId).Name);
        await TestWorkspace.AssertRefusedAsync(Refusal.FormChangeNotAllowed, () => OpenAsync(Cast.Mona, summary.Id));

        await OpenAsync(Cast.Dina, summary.Id);
        Assert.Contains(await Forms.Of(Cast.Omar).GetOfferedFormsAsync(new OfferedFormsQuery(), Ct), offered => offered.Name == "Requests");
        long task = await Forms.SendAsync((Cast.Omar, summary.Id, "Banner"), filling =>
        {
            foreach (QuestionAnswer answer in filling.Answers.Where(answer => answer.Question.Options.Count > 0))
                FormCast.Pick(answer, 0);
        });
        TaskDetail sent = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(["Urgent"], sent.Tags.Select(tag => tag.Name));
        Assert.Equal(risky.Options[0].Id, sent.Fields.Single(field => field.FieldId == risky.Id).OptionId);
    }

    [Fact]
    public async Task A_form_takes_only_a_role_filled_by_a_team()
    {
        await AddFormAsync("Requests", content => content.Target = FormTarget.Role(CrewId));

        ProjectFromTemplate toTeam = await UseAsync(new TemplateRoleFill(CrewId, TeamId: AirId));
        ProjectFromTemplate toPerson = await UseAsync(With(CrewId, Cast.Dina));
        ProjectFromTemplate skipped = await UseAsync();

        Assert.Empty(toTeam.FormsWithoutTeam);
        Assert.Equal(new FormTarget(AirId), (await OnlyFormAsync(toTeam.ProjectId)).Target);
        foreach (ProjectFromTemplate made in new[] { toPerson, skipped })
        {
            Assert.Equal(["Requests"], made.FormsWithoutTeam);
            Assert.True((await OnlyFormAsync(made.ProjectId)).Target.IsNobody);
        }
    }

    [Fact]
    public async Task Task_templates_give_a_task_for_a_role_to_whoever_filled_it()
    {
        long highId = (await OptionsAsync())[1].Id;
        await AddTaskTemplateAsync("Launch", form =>
        {
            form.Tasks[0].Assignee = TemplateAssignee.Role(DesignerId);
            form.Tasks[0].Fields = [new Application.TaskTemplates.TemplateFieldForm { FieldId = Template.Fields[0].Id!.Value, OptionId = highId }];
            form.Tasks[0].TagIds = [Template.Tags[0].Id];
        });
        ProjectFromTemplate byPerson = await UseAsync(With(DesignerId, Cast.Dina));
        ProjectFromTemplate byTeam = await UseAsync(new TemplateRoleFill(DesignerId, TeamId: AirId));
        ProjectFromTemplate byStranger = await UseAsync(With(DesignerId, Cast.Omar));
        ProjectFromTemplate skipped = await UseAsync();

        Assert.Equal(TemplateAssignee.Person(Cast.Dina.Id, Cast.ArtId), (await FirstTaskAsync(byPerson.ProjectId)).Assignee);
        Assert.Equal(TemplateAssignee.Team(AirId), (await FirstTaskAsync(byTeam.ProjectId)).Assignee);
        Assert.Equal(TemplateAssignee.NOBODY, (await FirstTaskAsync(byStranger.ProjectId)).Assignee);
        TemplateTaskView task = await FirstTaskAsync(skipped.ProjectId);
        Assert.Equal(TemplateAssignee.NOBODY, task.Assignee);
        CustomFieldSummary risk = (await SetupOfAsync(skipped.ProjectId)).Risk;
        Assert.Equal((risk.Id, (long?)risk.Options[1].Id), (Assert.Single(task.Fields).FieldId, task.Fields[0].OptionId));
        Assert.Equal(["Urgent"], task.Tags.Select(tag => tag.Name));
        Assert.Equal((true, true, false, true), (byPerson.IsWhole, byTeam.IsWhole, byStranger.IsWhole, skipped.IsWhole));
        Assert.Equal(["Launch"], byStranger.PartialTaskTemplates);
    }

    [Fact]
    public async Task A_date_and_a_duration_of_a_template_task_are_kept_go_to_the_project_and_come_back_when_it_is_saved_as_a_template()
    {
        DateOnly day = new(2027, 1, 15);
        const int ninetyMinutes = 5400;
        ProjectTemplateForm setup = ProjectTemplateForm.From(Template);
        setup.Fields =
        [
            .. setup.Fields,
            new Application.ProjectTemplates.TemplateFieldForm { Name = "Ship by", Kind = CustomFieldKind.Date },
            new Application.ProjectTemplates.TemplateFieldForm { Name = "Effort", Kind = CustomFieldKind.Duration },
        ];
        await Templates(Cast.Mona).ChangeTemplateAsync(setup, Ct);
        long[] fieldIds = (await Templates(Cast.Mona).GetTemplateAsync(Template.Id, Ct)).Fields.Select(field => field.Id!.Value).ToArray();
        await AddTaskTemplateAsync("Launch", form => form.Tasks[0].Fields =
        [
            new Application.TaskTemplates.TemplateFieldForm { FieldId = fieldIds[1], Date = day },
            new Application.TaskTemplates.TemplateFieldForm { FieldId = fieldIds[2], Seconds = ninetyMinutes },
        ]);

        long projectId = (await UseAsync()).ProjectId;
        long savedId = await Templates(Cast.Mona).SaveProjectAsTemplateAsync(new ProjectAsTemplateForm { ProjectId = projectId, Name = "Kept", TeamId = Cast.ArtId }, Ct);

        foreach (TemplateTaskView task in new[] { await FirstOfAsync(Template.Id), await FirstTaskAsync(projectId), await FirstOfAsync(savedId) })
            Assert.Equal([("Ship by", day, null), ("Effort", null, ninetyMinutes)], task.Fields.Select(field => (field.Name, field.Date, field.Seconds)));

        async Task<TemplateTaskView> FirstOfAsync(long templateId)
        {
            long taskTemplateId = Assert.Single((await Parts(Cast.Mona).GetPartsAsync(templateId, Ct)).TaskTemplates).Id;
            return (await TaskTemplates(Cast.Mona).GetTemplateAsync(taskTemplateId, Ct)).Tasks[0];
        }
    }

    [Fact]
    public async Task A_saved_project_gives_its_template_its_forms_rules_and_task_templates()
    {
        long section = await Rules.AddSectionAsync("Doing");
        await Rules.MakeAsync(("Into Doing", RuleCast.Added), RuleCast.MoveTo(section));
        long conditional = await Rules.MakeAsync(Cast.Mona, new RuleForm
        {
            Holder = RuleHolder.OfProject(Cast.ProjectId),
            Name = "Only there",
            Trigger = RuleCast.Completed,
            Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Section, Operator = FilterOperator.Is, Values = [$"{section}"] }] },
            Actions = [RuleCast.CreateIn(Cast.ProjectId, new RuleNewTaskForm { Name = "Next" })],
        });
        await Rules.Of(Cast.Mona).SetOnAsync(new RuleSwitchForm { RuleId = conditional }, Ct);
        long form = await Forms.OpenAsync(content => (content.Name, content.SectionId) = ("Banner", section));
        await Forms.Of(Cast.Dina).SetOfferedAsync(new FormOfferForm { FormId = form, IsOffered = true }, Ct);
        await new TaskTemplateCast(Cast).CreateOfAsync(new TemplateTaskForm { Name = "Launch", Assignee = TemplateAssignee.Person(Cast.Dina.Id, Cast.ArtId) });

        long templateId = await Templates(Cast.Mona).SaveProjectAsTemplateAsync(new ProjectAsTemplateForm { ProjectId = Cast.ProjectId, Name = "Kept", TeamId = Cast.ArtId }, Ct);

        ProjectTemplateParts parts = await Parts(Cast.Mona).GetPartsAsync(templateId, Ct);
        Assert.Equal([("Into Doing", true), ("Only there", false)], parts.Rules.Rules.Select(rule => (rule.Name, rule.IsOn)));
        Assert.All(parts.Rules.Rules, rule => Assert.Empty(rule.Faults));
        Assert.Equal([("Banner", true)], parts.Forms.Select(kept => (kept.Name, kept.IsOffered)));
        Assert.Equal(["Launch"], parts.TaskTemplates.Select(kept => kept.Name));

        long made = (await UseAsync(Cast.Mona, new ProjectFromTemplateForm { TemplateId = templateId, Name = "Again", TeamId = Cast.ArtId, OwnerId = Cast.Mona.Id })).ProjectId;
        ProjectDetail project = await Cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = made }, Ct);
        long own = project.Sections.Single(item => item.Name == "Doing").Id!.Value;
        IReadOnlyList<RuleView> rules = await RulesOfAsync(made);
        Assert.Equal(own, rules[0].Actions[0].SectionId);
        Assert.Equal([$"{own}"], rules[1].Conditions!.Conditions[0].Values);
        Assert.Equal(made, rules[1].Actions[0].ProjectId);
        Assert.All(rules, rule => Assert.Empty(rule.Faults));
        Assert.Equal((FormAudience.Nobody, (long?)own), ((await OnlyFormAsync(made)).Audience, (await OnlyFormAsync(made)).SectionId));
        Assert.Equal(TemplateAssignee.Person(Cast.Dina.Id, Cast.ArtId), (await FirstTaskAsync(made)).Assignee);
    }

    [Fact]
    public async Task A_template_of_a_Private_project_shows_no_other_Private_project_a_rule_names()
    {
        long hidden = await Cast.Mona.CreateProjectAsync("Secret merger", (Cast.ArtId, ItemVisibility.Private));
        await Rules.MakeAsync(("Copy over", RuleCast.Added), RuleCast.AddTo(hidden));
        long templateId = await Templates(Cast.Mona).SaveProjectAsTemplateAsync(new ProjectAsTemplateForm { ProjectId = Cast.ProjectId, Name = "Kept", TeamId = Cast.ArtId }, Ct);

        ProjectRules seen = await Parts(Cast.Omar).GetRulesAsync(templateId, Ct);
        Assert.DoesNotContain(seen.Choices.Projects, project => project.Id == hidden);
        Assert.DoesNotContain("Secret merger", System.Text.Json.JsonSerializer.Serialize(seen));

        ProjectFromTemplateForm form = new() { TemplateId = templateId, Name = "Elsewhere", TeamId = AirId, OwnerId = Huda.Id };
        ProjectFromTemplate made = await UseAsync(Huda, form);
        Assert.Equal(["Copy over"], made.RulesToFix);
        RuleView rule = Assert.Single((await Rules.Of(Huda).GetRulesAsync(made.ProjectId, Ct)).Rules);
        Assert.Null(Assert.Single(rule.Faults).Name);
        Assert.NotEqual(hidden, rule.Actions[0].ProjectId);
    }

    [Fact]
    public async Task A_saved_project_gives_its_template_and_that_a_new_project_the_branches_of_its_rules()
    {
        long section = await Rules.AddSectionAsync("Doing");
        long hidden = await Cast.Mona.CreateProjectAsync("Secret merger", (Cast.ArtId, ItemVisibility.Private));
        FilterCondition there = new() { Field = FilterField.Section, Operator = FilterOperator.Is, Values = [$"{section}"] };
        await Rules.MakeAsync(Cast.Mona, new RuleForm
        {
            Holder = RuleHolder.OfProject(Cast.ProjectId),
            Name = "Sort",
            Trigger = RuleCast.Added,
            Branches = [BranchCast.When(there, RuleCast.AddTo(hidden)).With(BranchCast.Named("Red", RuleCast.MoveTo(section))), BranchCast.Otherwise(RuleCast.MoveTo(section))],
        });

        long templateId = await Templates(Cast.Mona).SaveProjectAsTemplateAsync(new ProjectAsTemplateForm { ProjectId = Cast.ProjectId, Name = "Kept", TeamId = Cast.ArtId }, Ct);
        ProjectRules seen = await Parts(Cast.Omar).GetRulesAsync(templateId, Ct);
        Assert.DoesNotContain("Secret merger", System.Text.Json.JsonSerializer.Serialize(seen));
        long made = (await UseAsync(Cast.Mona, new ProjectFromTemplateForm { TemplateId = templateId, Name = "Again", TeamId = Cast.ArtId, OwnerId = Cast.Mona.Id })).ProjectId;

        ProjectDetail project = await Cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = made }, Ct);
        long own = project.Sections.Single(item => item.Name == "Doing").Id!.Value;
        RuleView rule = Assert.Single(await RulesOfAsync(made));
        Assert.Equal([$"{own}"], rule.Branches[0].Conditions!.Conditions[0].Values);
        Assert.Equal([hidden, null], rule.Branches.Select(branch => branch.Actions[0].ProjectId));
        Assert.Equal([own, own], [rule.Branches[0].Branches[0].Actions[0].SectionId, rule.Branches[1].Actions[0].SectionId]);
    }

    private static RuleActionForm ToRole(long roleId) => new() { Kind = RuleActionKind.Assign, RoleId = roleId };

    /// <summary>The options of the template's field Risk: Low and High.</summary>
    private async Task<IReadOnlyList<CustomFieldOptionSummary>> OptionsAsync() => (await Parts(Cast.Mona).GetRuleChoicesAsync(Template.Id, null, Ct)).Fields.Single().Options;

    private async Task<long> AddFormAsync(string name, Action<FormContentForm>? change = null)
    {
        long id = await Parts(Cast.Mona).CreateFormAsync(new NewTemplateFormForm { TemplateId = Template.Id, Name = name }, Ct);
        TemplateFormDetail form = await Parts(Cast.Mona).GetFormAsync(id, Ct);
        change?.Invoke(form.Content);
        await Parts(Cast.Mona).SaveFormAsync(new TemplateFormContentForm { Content = form.Content, Version = form.Version }, Ct);
        return id;
    }

    private async Task<TemplateTaskView> FirstTaskAsync(long projectId)
    {
        long id = Assert.Single((await TaskTemplates(Cast.Mona).GetTemplatesAsync(projectId, Ct)).Templates).Id;
        return (await TaskTemplates(Cast.Mona).GetTemplateAsync(id, Ct)).Tasks[0];
    }

    private async Task<FormBuilderView> OnlyFormAsync(long projectId) =>
        await Forms.Of(Cast.Dina).GetFormAsync(Assert.Single((await Forms.Of(Cast.Dina).GetFormsAsync(projectId, Ct)).Forms).Id, Ct);

    private Task OpenAsync(TestWorkspace.Member member, long formId) => Forms.Of(member).SetAudienceAsync(new FormAudienceForm { FormId = formId, Audience = FormAudience.Organisation }, Ct);
}
