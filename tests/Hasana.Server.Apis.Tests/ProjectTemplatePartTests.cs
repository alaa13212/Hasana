using Hasana.Application.Attachments;
using Hasana.Application.Filtering;
using Hasana.Application.Forms;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Forms;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>The Forms, Rules and Task templates in a project template, changed there.</summary>
public sealed class ProjectTemplatePartTests(PostgresContainer postgres) : ProjectTemplatePartsTestsBase(postgres)
{
    [Fact]
    public async Task Whoever_works_on_the_teams_projects_changes_the_parts_and_a_reader_reads_them()
    {
        long rule = await AddRuleAsync(("Say so", RuleCast.Added), RuleCast.Say("Hello"));
        long form = await AddFormAsync("Requests");
        await AddTaskTemplateAsync("Launch");

        ProjectTemplateParts seen = await Parts(Cast.Omar).GetPartsAsync(Template.Id, Ct);
        Assert.Equal((false, 1), (seen.Rules.CanChange, seen.Rules.Rules.Count));
        Assert.Equal(["Requests"], seen.Forms.Select(item => item.Name));
        Assert.Equal(["Launch"], seen.TaskTemplates.Select(item => item.Name));
        Func<Task>[] changes =
        [
            () => Parts(Cast.Omar).CreateFormAsync(new NewTemplateFormForm { TemplateId = Template.Id, Name = "Mine" }, Ct),
            () => Parts(Cast.Omar).GetFormAsync(form, Ct),
            () => Parts(Cast.Omar).SaveRuleAsync(new TemplateRuleForm { TemplateId = Template.Id, Rule = RuleOf(("Mine", RuleCast.Added), RuleCast.Say("Hi")) }, Ct),
            () => Parts(Cast.Omar).GetRuleChoicesAsync(Template.Id, null, Ct),
            () => Parts(Cast.Omar).SwitchPartAsync(new TemplatePartSwitchForm { PartId = rule }, Ct),
            () => Parts(Cast.Omar).MovePartAsync(new MoveTemplatePartForm { PartId = rule, Places = 1 }, Ct),
            () => Parts(Cast.Omar).DeletePartAsync(rule, Ct),
            () => TaskTemplates(Cast.Omar).CreateTemplateAsync(new NewTaskTemplateForm { ProjectTemplateId = Template.Id, Name = "Mine" }, Ct),
        ];
        foreach (Func<Task> change in changes)
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectTemplateChangeNotAllowed, change);

        await Parts(Cast.Dina).DeletePartAsync(rule, Ct);
        await Parts(Cast.Dina).DeletePartAsync(form, Ct);
        seen = await Parts(Cast.Dina).GetPartsAsync(Template.Id, Ct);
        Assert.Equal((0, 0), (seen.Rules.Rules.Count, seen.Forms.Count));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTemplatePart, () => Parts(Cast.Dina).DeletePartAsync(form, Ct));
        Assert.Equal("Dina Saleh", (await Templates(Cast.Mona).GetTemplateAsync(Template.Id, Ct)).LastChange?.Name);
    }

    [Fact]
    public async Task Parts_move_among_their_own_kind_and_switch()
    {
        long first = await AddRuleAsync(("First", RuleCast.Added), RuleCast.Say("Hello"));
        await AddRuleAsync(("Second", RuleCast.Added), RuleCast.Say("Hello"));
        await AddFormAsync("Alpha");
        long beta = await AddFormAsync("Beta");

        await Parts(Cast.Mona).MovePartAsync(new MoveTemplatePartForm { PartId = first, Places = 1 }, Ct);
        await Parts(Cast.Mona).MovePartAsync(new MoveTemplatePartForm { PartId = beta, Places = -1 }, Ct);
        await Parts(Cast.Mona).SwitchPartAsync(new TemplatePartSwitchForm { PartId = first }, Ct);
        await Parts(Cast.Mona).SwitchPartAsync(new TemplatePartSwitchForm { PartId = beta, IsOn = true }, Ct);

        ProjectTemplateParts seen = await Parts(Cast.Mona).GetPartsAsync(Template.Id, Ct);
        Assert.Equal([("Second", true), ("First", false)], seen.Rules.Rules.Select(rule => (rule.Name, rule.IsOn)));
        Assert.Equal([("Beta", true), ("Alpha", false)], seen.Forms.Select(form => (form.Name, form.IsOffered)));
        TemplateFormDetail form = await Parts(Cast.Mona).GetFormAsync(beta, Ct);
        form.Content.Target = FormTarget.NOBODY;
        await SaveFormAsync(form);
        await TestWorkspace.AssertRefusedAsync(Refusal.FormNotOfferable, () => Parts(Cast.Mona).SwitchPartAsync(new TemplatePartSwitchForm { PartId = beta, IsOn = true }, Ct));
    }

    [Fact]
    public async Task A_save_over_someone_elses_is_refused_until_it_names_their_version()
    {
        long ruleId = await AddRuleAsync(("Say so", RuleCast.Added), RuleCast.Say("Hello"));
        long formId = await AddFormAsync("Requests");
        RuleForm mine = await RuleFormAsync(ruleId);
        TemplateFormDetail myForm = await Parts(Cast.Mona).GetFormAsync(formId, Ct);
        RuleForm theirs = await RuleFormAsync(ruleId);
        theirs.Name = "Theirs";
        await Parts(Cast.Dina).SaveRuleAsync(new TemplateRuleForm { TemplateId = Template.Id, Rule = theirs }, Ct);
        myForm.Content.Name = "Theirs";
        await Parts(Cast.Dina).SaveFormAsync(new TemplateFormContentForm { Content = myForm.Content, Version = myForm.Version }, Ct);

        mine.Name = "Mine";
        myForm.Content.Name = "Mine";
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleSavedMeanwhile, () => Parts(Cast.Mona).SaveRuleAsync(new TemplateRuleForm { TemplateId = Template.Id, Rule = mine }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.TemplatePartSavedMeanwhile, () => SaveFormAsync(myForm));
        TemplateFormDetail now = await Parts(Cast.Mona).GetFormAsync(formId, Ct);
        Assert.Equal(("Theirs", "Dina Saleh"), (now.Content.Name, now.LastSave.Name));
        await Parts(Cast.Mona).SaveFormAsync(new TemplateFormContentForm { Content = myForm.Content, Version = now.Version }, Ct);
        Assert.Equal("Mine", (await Parts(Cast.Mona).GetFormAsync(formId, Ct)).Content.Name);
    }

    [Fact]
    public async Task Of_two_saves_at_once_over_one_version_only_one_is_kept()
    {
        long ruleId = await AddRuleAsync(("Say so", RuleCast.Added), RuleCast.Say("Hello"));
        long formId = await AddFormAsync("Requests");
        RuleForm rule = await RuleFormAsync(ruleId);
        TemplateFormDetail form = await Parts(Cast.Mona).GetFormAsync(formId, Ct);

        foreach ((Refusal expected, Func<TestWorkspace.Member, Task> save) in new (Refusal, Func<TestWorkspace.Member, Task>)[]
                 {
                     (Refusal.RuleSavedMeanwhile, member => Parts(member).SaveRuleAsync(new TemplateRuleForm { TemplateId = Template.Id, Rule = rule }, Ct)),
                     (Refusal.TemplatePartSavedMeanwhile, member => Parts(member).SaveFormAsync(new TemplateFormContentForm { Content = form.Content, Version = form.Version }, Ct)),
                 })
        {
            List<Refusal?> outcomes = [null, null];
            await Cast.Workspace.WhileHeldAsync($"SELECT 1 FROM project_templates WHERE id = {Template.Id} FOR UPDATE",
                async () => outcomes[0] = await TestWorkspace.OutcomeAsync(() => save(Cast.Mona)), async () => outcomes[1] = await TestWorkspace.OutcomeAsync(() => save(Cast.Dina)));

            Assert.Equal([null, expected], outcomes.OrderBy(outcome => outcome is not null));
        }
    }

    [Fact]
    public async Task A_template_holds_no_more_forms_and_rules_than_a_project()
    {
        for (int count = 0; count < Form.MAX_PER_PROJECT; count++)
            await AddFormAsync($"Form {count}");

        for (int count = 0; count < Rule.MAX_PER_HOLDER; count++)
            await AddRuleAsync(($"Rule {count}", RuleCast.Added), RuleCast.Say("Hello"));

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyForms, () => AddFormAsync("One more"));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyRules, () => AddRuleAsync(("One more", RuleCast.Added), RuleCast.Say("Hello")));
    }

    [Fact]
    public async Task Rules_with_many_conditions_between_them_are_read_and_made()
    {
        for (int count = 0; count < 3; count++)
        {
            RuleForm rule = RuleOf(($"Rule {count}", RuleCast.Added), RuleCast.Say("Hello"));
            rule.Conditions = new FilterGroup
            {
                Conditions = Enumerable.Range(0, 30).Select(_ => new FilterCondition { Field = FilterField.Section, Operator = FilterOperator.Is, Values = [$"{BuildId}"] }).ToList(),
            };
            await Parts(Cast.Mona).SaveRuleAsync(new TemplateRuleForm { TemplateId = Template.Id, Rule = rule }, Ct);
        }

        Assert.All((await Parts(Cast.Omar).GetRulesAsync(Template.Id, Ct)).Rules, rule => Assert.Empty(rule.Faults));

        Assert.All(await RulesOfAsync((await UseAsync()).ProjectId), rule => Assert.Equal((0, 30), (rule.Faults.Count, rule.Conditions!.Conditions.Count)));
    }

    [Fact]
    public async Task A_choice_linked_to_a_field_offers_the_options_the_field_has_now()
    {
        IReadOnlyList<CustomFieldOptionSummary> options = (await Parts(Cast.Mona).GetRuleChoicesAsync(Template.Id, null, Ct)).Fields.Single().Options;
        long formId = await AddFormAsync("Requests");
        TemplateFormDetail form = await Parts(Cast.Mona).GetFormAsync(formId, Ct);
        FormQuestionForm risk = FormCast.Choice((FormQuestionKind.SingleChoice, "How risky?"), "Low", "High");
        risk.CustomFieldId = Template.Fields[0].Id;
        risk.Fills = FormAnswerPlace.CustomField;
        risk.Options = risk.Options.Zip(options, (option, own) => option with { FieldOptionId = own.Id }).ToList();
        form.Content.Questions.Add(risk);
        await SaveFormAsync(form);

        await ChangeOptionsAsync("Small", "High", "Huge");
        Assert.Equal(["Small", "High", "Huge"], await OfferedAsync());

        await ChangeOptionsAsync("Small");
        Assert.Equal(["Small"], await OfferedAsync());
        long made = Assert.Single((await Forms.Of(Cast.Dina).GetFormsAsync((await UseAsync()).ProjectId, Ct)).Forms).Id;
        Assert.Equal(["Small"], (await Forms.Of(Cast.Dina).GetFormAsync(made, Ct)).Questions.Single(question => question.Label == "How risky?").Options.Select(option => option.Name));

        async Task<IEnumerable<string>> OfferedAsync() =>
            (await Parts(Cast.Mona).GetFormAsync(formId, Ct)).Content.Questions.Single(question => question.Label == "How risky?").Options.Select(option => option.Name);
    }

    [Fact]
    public async Task A_file_of_a_task_of_the_template_is_not_removed_on_its_own()
    {
        long templateId = await TaskTemplates(Cast.Mona).CreateTemplateAsync(new NewTaskTemplateForm { ProjectTemplateId = Template.Id, Name = "Launch" }, Ct);
        AttachmentCalls files = new(Cast.Workspace, Cast.Mona);
        long file = await files.UploadAsync(new AttachmentPlace { TaskTemplateId = templateId }, "brief.png");
        TaskTemplateForm form = TaskTemplateForm.From(await TaskTemplates(Cast.Mona).GetTemplateAsync(templateId, Ct));
        form.Tasks[0].Files = [new TemplateFile("brief.png", file)];
        await TaskTemplates(Cast.Mona).ChangeTemplateAsync(form, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => files.Service.RemoveAsync(file, Ct));

        Assert.Equal([file], (await TaskTemplates(Cast.Mona).GetTemplateAsync(templateId, Ct)).Tasks[0].Files.Select(item => item.Id));
    }

    [Fact]
    public async Task What_the_template_does_not_have_is_refused()
    {
        const long sectionId = long.MaxValue;
        (Refusal Expected, RuleActionForm Action)[] actions =
        [
            (Refusal.UnknownSection, RuleCast.MoveTo(sectionId)),
            (Refusal.UnknownTemplateRole, new RuleActionForm { Kind = RuleActionKind.Assign, RoleId = 0 }),
            (Refusal.UnknownField, RuleCast.ClearField(0)),
            (Refusal.UnknownTag, RuleCast.AddTag(0)),
            (Refusal.UnknownProject, RuleCast.AddTo(long.MaxValue)),
            (Refusal.IncompleteRule, new RuleActionForm { Kind = RuleActionKind.Assign }),
        ];
        foreach ((Refusal expected, RuleActionForm action) in actions)
            await TestWorkspace.AssertRefusedAsync(expected, () => AddRuleAsync(("Wrong", RuleCast.Added), action));

        long formId = await AddFormAsync("Requests");
        (Refusal Expected, Action<FormContentForm> Spoil)[] contents =
        [
            (Refusal.UnknownTemplateRole, content => content.Target = FormTarget.Role(0)),
            (Refusal.UnknownTeam, content => content.Target = new FormTarget(0)),
            (Refusal.UnknownSection, content => content.SectionId = sectionId),
            (Refusal.MissingFormName, content => content.Name = " "),
        ];
        foreach ((Refusal expected, Action<FormContentForm> spoil) in contents)
        {
            TemplateFormDetail form = await Parts(Cast.Mona).GetFormAsync(formId, Ct);
            spoil(form.Content);
            await TestWorkspace.AssertRefusedAsync(expected, () => SaveFormAsync(form));
        }

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTemplateRole, () => Rules.MakeAsync(("Wrong", RuleCast.Added), new RuleActionForm { Kind = RuleActionKind.Assign, RoleId = DesignerId }));
    }

    [Fact]
    public async Task What_a_removed_role_section_or_field_was_named_by_needs_fixing_and_a_renamed_one_does_not()
    {
        CustomFieldSummary risk = (await Parts(Cast.Mona).GetRuleChoicesAsync(Template.Id, null, Ct)).Fields.Single();
        await AddRuleAsync(("Kept", RuleCast.Added), RuleCast.PickOption(risk.Id, risk.Options[1].Id));
        await AddRuleAsync(("Role", RuleCast.Added), new RuleActionForm { Kind = RuleActionKind.Assign, RoleId = CrewId });
        await AddRuleAsync(("Section", RuleCast.MovedTo(BuildId)), RuleCast.Say("Hello"));
        await AddTaskTemplateAsync("Launch", form => form.Tasks[0].Assignee = TemplateAssignee.Role(CrewId));
        ProjectTemplateForm change = ProjectTemplateForm.From(await Templates(Cast.Mona).GetTemplateAsync(Template.Id, Ct));
        change.Roles = [new TemplateRoleAnswer(DesignerId, "Designer")];
        change.Sections = [];
        change.Fields[0].Name = "Danger";
        change.Fields[0].OptionNames = ["Small", "High", "Huge"];
        await Templates(Cast.Mona).ChangeTemplateAsync(change, Ct);

        ProjectTemplateParts seen = await Parts(Cast.Mona).GetPartsAsync(Template.Id, Ct);
        Assert.Equal([("Kept", RuleHealth.Works), ("Role", RuleHealth.SkipsActions), ("Section", RuleHealth.Stops)], seen.Rules.Rules.Select(rule => (rule.Name, rule.Health)));
        CustomFieldSummary danger = (await Parts(Cast.Mona).GetRuleChoicesAsync(Template.Id, null, Ct)).Fields.Single();
        Assert.Equal((risk.Id, "Danger"), (danger.Id, danger.Name));
        Assert.Equal([(risk.Options[0].Id, "Small"), (risk.Options[1].Id, "High")], danger.Options.Take(2).Select(option => (option.Id, option.Name)));
        Assert.Equal(TemplateAssignee.NOBODY, (await TaskTemplates(Cast.Mona).GetTemplateAsync(seen.TaskTemplates[0].Id, Ct)).Tasks[0].Assignee);
    }

    [Fact]
    public async Task A_rule_of_a_template_filters_by_the_templates_own_section_and_field()
    {
        CustomFieldSummary risk = (await Parts(Cast.Mona).GetRuleChoicesAsync(Template.Id, null, Ct)).Fields.Single();
        RuleForm rule = RuleOf(("Risky", RuleCast.Added), RuleCast.Say("Careful"));
        rule.Conditions = new FilterGroup
        {
            Conditions =
            [
                new FilterCondition { Field = FilterField.Section, Operator = FilterOperator.Is, Values = [$"{BuildId}"] },
                new FilterCondition { Field = FilterField.CustomField, FieldId = risk.Id, CustomName = risk.Name, CustomKind = CustomFieldKind.Dropdown, Operator = FilterOperator.Is, Values = ["High"] },
            ],
        };
        await Parts(Cast.Mona).SaveRuleAsync(new TemplateRuleForm { TemplateId = Template.Id, Rule = rule }, Ct);
        ProjectRules seen = await Parts(Cast.Omar).GetRulesAsync(Template.Id, Ct);
        Assert.Empty(Assert.Single(seen.Rules).Faults);
        Assert.Contains(seen.ConditionNames.Items, name => name.Name == "Build");

        long made = (await UseAsync()).ProjectId;

        (long buildId, CustomFieldSummary own) = await SetupOfAsync(made);
        RuleView copy = Assert.Single(await RulesOfAsync(made));
        Assert.Empty(copy.Faults);
        Assert.Equal($"{buildId}", copy.Conditions!.Conditions[0].Values[0]);
        Assert.Equal(own.Id, copy.Conditions.Conditions[1].FieldId);
    }

    [Fact]
    public async Task Deleting_a_template_leaves_what_was_made_from_it()
    {
        await AddRuleAsync(("Say so", RuleCast.Added), RuleCast.Say("Hello"));
        await AddFormAsync("Requests");
        await AddTaskTemplateAsync("Launch");
        long made = (await UseAsync()).ProjectId;

        await Templates(Cast.Mona).DeleteTemplateAsync(Template.Id, Ct);

        Assert.Single(await RulesOfAsync(made));
        Assert.Single((await Forms.Of(Cast.Dina).GetFormsAsync(made, Ct)).Forms);
        Assert.Single((await TaskTemplates(Cast.Mona).GetTemplatesAsync(made, Ct)).Templates);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProjectTemplate, () => Parts(Cast.Mona).GetPartsAsync(Template.Id, Ct));
    }

    private async Task ChangeOptionsAsync(params string[] names)
    {
        ProjectTemplateForm change = ProjectTemplateForm.From(await Templates(Cast.Mona).GetTemplateAsync(Template.Id, Ct));
        change.Fields[0].OptionNames = [.. names];
        await Templates(Cast.Mona).ChangeTemplateAsync(change, Ct);
    }

    private async Task<long> AddFormAsync(string name) => await Parts(Cast.Mona).CreateFormAsync(new NewTemplateFormForm { TemplateId = Template.Id, Name = name }, Ct);

    private Task<int> SaveFormAsync(TemplateFormDetail form) => Parts(Cast.Mona).SaveFormAsync(new TemplateFormContentForm { Content = form.Content, Version = form.Version }, Ct);

    private async Task<RuleForm> RuleFormAsync(long partId) =>
        RuleForm.From((await Parts(Cast.Mona).GetRulesAsync(Template.Id, Ct)).Rules.Single(rule => rule.Id == partId), RuleHolder.OfProject(0));
}
