using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Changes;
using Hasana.Application.Filtering;
using Hasana.Application.Forms;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Rules;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>The Template roles, Forms, Rules, Task templates and review rules of a project template, on its page and in their builders.</summary>
public sealed class ProjectTemplatePartScreenTests : LocalisedContextBase
{
    /// <summary>The fields a condition within one project offers, in their order.</summary>
    private static readonly FilterField[] IN_PROJECT = FilterFields.FieldsOf(FilterOf.Tasks).Where(field => field != FilterField.Project).ToArray();

    private ProjectTemplateDetail _template = TemplateAnswers.WithRoles();
    private TemplateFormDetail _form = FormWith(new FormTarget(null), isOffered: true);

    private string Address => new Uri(Services.GetRequiredService<NavigationManager>().Uri).AbsolutePath;

    public ProjectTemplatePartScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        TemplateAnswers.LetWorkOnProjects(Server);
        TemplateAnswers.AnswerParts(Server, TemplateAnswers.PARTS);
        Server.Answer<IProjectTemplateService, ProjectTemplateDetail>(service => service.GetTemplateAsync(0, default), () => _template);
        Server.Answer<IProjectTemplateService>(service => service.ChangeTemplateAsync(default!, default));
        Server.Answer<IProjectTemplateService>(service => service.SetReviewRulesAsync(default!, default));
        Server.Answer<IProjectTemplatePartService, TemplateFormDetail>(service => service.GetFormAsync(0, default), () => _form);
        Server.Answer<IProjectTemplatePartService, int>(service => service.SaveFormAsync(default!, default), 5);
        Server.Answer<IProjectTemplatePartService, SavedRule>(service => service.SaveRuleAsync(default!, default), new SavedRule(TemplateAnswers.HAND_OVER, 2));
        Server.Answer<IProjectTemplatePartService>(service => service.MovePartAsync(default!, default));
        Server.Answer<IProjectTemplatePartService>(service => service.SwitchPartAsync(default!, default));
        Server.Answer<IProjectTemplatePartService>(service => service.DeletePartAsync(0, default));
    }

    [Theory]
    [InlineData("en", "Offered once it opens", "When A task is assigned to whoever fills “المطبعة”", "Then Assign the task to whoever fills “Designer”")]
    [InlineData("ar", "يُعرض عند فتحه", "«المطبعة»", "«Designer»")]
    public void The_page_lists_the_forms_rules_and_task_templates_with_what_each_does(string code, string offered, string when, string then)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectTemplatePage> page = ShowTemplate();

        Assert.Equal(["Banner request", "طلب فيديو"], NamesIn(page, "template-forms"));
        Assert.Equal(offered, page.Find($"#template-form-offered-{TemplateAnswers.BANNER}").TextContent);
        Assert.Empty(page.FindAll($"#template-form-offered-{TemplateAnswers.VIDEO}"));
        Assert.Equal($"/project-templates/71/forms/{TemplateAnswers.BANNER}", page.Find($"#template-forms-{TemplateAnswers.BANNER}").GetAttribute("href"));
        Assert.Equal($"/project-templates/71/rules/{TemplateAnswers.HAND_OVER}", page.Find($"#template-rules-{TemplateAnswers.HAND_OVER}").GetAttribute("href"));
        Assert.Equal("/project-templates/71/rules/new", page.Find("#new-template-rule").GetAttribute("href"));
        Assert.Contains(when, Flat(page.Find("#template-rules").TextContent));
        Assert.Contains(then, Flat(page.Find("#template-rules").TextContent));
        Assert.Equal($"/project-templates/71/task-templates/{TaskTemplateAnswers.TRAILER}", page.Find("#template-task-templates a").GetAttribute("href"));
        Assert.Empty(page.FindAll(".badge-error"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_reader_sees_the_parts_and_roles_and_nothing_that_changes_them(string code)
    {
        UseLanguage(code);
        _template = _template with { CanChange = false, LastChange = null };
        Server.Answer<IProjectTemplateService, ProjectReviewRules>(service => service.GetReviewRulesAsync(0, default), new ProjectReviewRules(true, false, [], false));

        IRenderedComponent<ProjectTemplatePage> page = ShowTemplate();

        Assert.Equal(["Designer", "المطبعة"], page.FindAll("#template-role-list li").Select(row => row.TextContent.Trim()));
        Assert.Empty(page.FindAll("#create-template-form, #new-template-rule, #create-task-template, #edit-review-rules-open, #template-forms a, #template-rules [role=switch], #template-rules input"));
        Assert.Empty(page.FindAll($"#template-forms-actions-{TemplateAnswers.BANNER}-button, #template-rules-actions-{TemplateAnswers.HAND_OVER}-button"));
        Assert.NotEmpty(page.FindAll("#review-rules li"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Needs fixing")]
    [InlineData("ar", "تحتاج إلى إصلاح")]
    public void A_rule_that_names_something_gone_from_the_template_is_marked(string code, string mark)
    {
        UseLanguage(code);
        RuleView broken = TemplateAnswers.RULE with { Faults = [new RuleFault(new RulePart(RuleStepKind.Trigger, null, RuleThing.Role, TemplateAnswers.PRINTERS), RuleFaultReason.Removed, null)] };
        TemplateAnswers.AnswerParts(Server, TemplateAnswers.PARTS with { Rules = TemplateAnswers.RulesOf(broken) with { Choices = TemplateAnswers.CHOICES with { Roles = [TemplateAnswers.CHOICES.Roles[0]] } } });

        IRenderedComponent<ProjectTemplatePage> page = ShowTemplate();

        Assert.Equal(mark, page.Find($"#template-rule-fixing-{TemplateAnswers.HAND_OVER}").TextContent);
    }

    [Fact]
    public void Forms_and_rules_are_made_moved_switched_and_deleted_in_the_template()
    {
        Server.Answer<IProjectTemplatePartService, long>(service => service.CreateFormAsync(default!, default), 733);
        IRenderedComponent<ProjectTemplatePage> page = ShowTemplate();

        page.Find($"#template-forms-actions-{TemplateAnswers.BANNER}-button").Click();
        page.Find($"#template-forms-down-{TemplateAnswers.BANNER}").Click();
        page.Find($"#template-rules input[type=checkbox]").Change(false);
        page.Find($"#template-rules-actions-{TemplateAnswers.HAND_OVER}-button").Click();
        page.Find($"#template-rules-delete-{TemplateAnswers.HAND_OVER}-confirm").Click();
        page.Find("#new-template-form-name").Change("Poster");
        page.Find("#create-template-form-form").Submit();

        MoveTemplatePartForm moved = Assert.Single(Server.Sent<IProjectTemplatePartService, MoveTemplatePartForm>(service => service.MovePartAsync(default!, default)));
        Assert.Equal((TemplateAnswers.BANNER, 1), (moved.PartId, moved.Places));
        TemplatePartSwitchForm switched = Assert.Single(Server.Sent<IProjectTemplatePartService, TemplatePartSwitchForm>(service => service.SwitchPartAsync(default!, default)));
        Assert.Equal((TemplateAnswers.HAND_OVER, false), (switched.PartId, switched.IsOn));
        Assert.Equal([TemplateAnswers.HAND_OVER], Server.Sent<IProjectTemplatePartService, long>(service => service.DeletePartAsync(0, default)));
        NewTemplateFormForm made = Assert.Single(Server.Sent<IProjectTemplatePartService, NewTemplateFormForm>(service => service.CreateFormAsync(default!, default)));
        Assert.Equal((TemplateAnswers.RELEASE, "Poster"), (made.TemplateId, made.Name));
        Assert.Equal("/project-templates/71/forms/733", Address);
    }

    [Theory]
    [InlineData("en", "Designer", "Role 3")]
    [InlineData("ar", "Designer", "الدور 3")]
    public void Roles_are_named_with_the_rest_of_the_template(string code, string first, string third)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectTemplatePage> page = ShowTemplate();
        Assert.Equal(first, page.Find("#template-roles-0").GetAttribute("value"));
        Assert.Equal($"{ProjectRole.MAX_LABEL_LENGTH}", page.Find("#template-roles-0").GetAttribute("maxlength"));

        page.Find("#template-roles-add").Click();
        Assert.Contains(third, page.Find("#template-roles-2").Closest("li")!.InnerHtml);
        page.Find("#template-roles-2").Change("Reviewer");
        page.Find("#template-form").Submit();

        ProjectTemplateForm sent = Assert.Single(Server.Sent<IProjectTemplateService, ProjectTemplateForm>(service => service.ChangeTemplateAsync(default!, default)));
        Assert.Equal([(TemplateAnswers.DESIGNER, "Designer"), (TemplateAnswers.PRINTERS, "المطبعة"), (null, "Reviewer")], sent.Roles.Select(role => (role.Id, role.Name)));
    }

    [Theory]
    [InlineData("en", "A new project starts with these when its team is the template's or below it")]
    [InlineData("ar", "يبدأ المشروع الجديد بهذه القواعد إذا كان فريقه هو فريق القالب أو تحته")]
    public void The_review_rules_of_the_template_are_changed_apart_from_the_rest(string code, string hint)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectTemplatePage> page = ShowTemplate();
        Assert.Contains(hint, page.Find("#review-rules-section").TextContent);

        page.Find("#merge-required").Change(true);
        page.Find("#edit-review-rules-form").Submit();

        TemplateReviewRulesForm sent = Assert.Single(Server.Sent<IProjectTemplateService, TemplateReviewRulesForm>(service => service.SetReviewRulesAsync(default!, default)));
        Assert.Equal((TemplateAnswers.RELEASE, true), (sent.TemplateId, sent.Rules.ShouldRequireMerge));
        Assert.Empty(Server.CallsTo<IProjectTemplateService>(service => service.ChangeTemplateAsync(default!, default)));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_condition_of_a_template_rule_calls_a_form_of_the_template_by_its_name(string code)
    {
        const long form = ProjectTemplatePart.FIRST_FORM_ID + TemplateAnswers.BANNER;
        UseLanguage(code);
        FilterCondition condition = new() { Field = FilterField.Form, Operator = FilterOperator.Is, Values = [form.ToString(CultureInfo.InvariantCulture)] };
        RuleView rule = TemplateAnswers.RULE with { Conditions = new FilterGroup { Conditions = [condition] } };
        Server.Answer<IProjectTemplatePartService, ProjectRules>(service => service.GetRulesAsync(0, default), TemplateAnswers.RulesOf(rule));
        Server.Answer<IProjectTemplatePartService, RuleChoices>(service => service.GetRuleChoicesAsync(0, null, default), TemplateAnswers.CHOICES with { Forms = [new FilterChoice(form, "Banner request")] });
        Server.Answer<ISearchService, SearchNames>(service => service.NameAsync(default!, default), new SearchNames([new SearchName(FilterValueType.Form, form, null)]));

        IRenderedComponent<RulePage> page = Render<RulePage>(parameters => parameters.Add(shown => shown.TemplateId, TemplateAnswers.RELEASE).Add(shown => shown.RuleId, TemplateAnswers.HAND_OVER));

        Assert.Contains("Banner request", page.Find("#rule-conditions").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Assign the task to whoever fills “Designer”")]
    [InlineData("ar", "«Designer»")]
    public void A_rule_of_the_template_names_roles_and_shows_no_runs(string code, string does)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = ShowNewRule();
        page.Find("#rule-name").Change("Send on");
        page.Find("#rule-trigger").Click();
        page.Find("#rule-choice-RuleTriggerKindAssignedToTeamChosen").Click();
        Pick(page, ("rule-trigger-role", "المطبعة"));
        page.Find("#rule-action-0").Click();
        page.Find("#rule-choice-RuleActionKindAssign").Click();
        page.Find("#rule-action-to-role").Click();
        Pick(page, ("rule-action-role", "Designer"));

        Assert.Contains(does, page.Find("#rule-action-0").TextContent);
        Assert.Empty(page.FindAll("#rule-tabs, #rule-matches"));
        AssertFitsAPhone(page);
        page.Find("#rule-builder").Submit();

        TemplateRuleForm sent = Assert.Single(Server.Sent<IProjectTemplatePartService, TemplateRuleForm>(service => service.SaveRuleAsync(default!, default)));
        Assert.Equal((TemplateAnswers.RELEASE, "Send on"), (sent.TemplateId, sent.Rule.Name));
        Assert.Equal((TemplateAnswers.PRINTERS, null), (sent.Rule.Trigger.RoleId, sent.Rule.Trigger.TeamId));
        Assert.Equal(RuleEffect.Of(RuleActionKind.Assign) with { RoleId = TemplateAnswers.DESIGNER }, sent.Rule.Actions[0].ToEffect());
        Assert.Equal("/project-templates/71", Address);
    }

    [Theory]
    [InlineData("en", "Designer (role)", "Assignee: whoever fills “Designer”", "Assignee is not whoever fills “Designer”")]
    [InlineData("ar", "Designer (دور)", "المكلَّف: من يشغل دور «Designer»", "من يشغل دور «Designer»")]
    public void A_condition_of_the_template_names_roles_next_to_people_and_teams(string code, string offered, string says, string denies)
    {
        UseLanguage(code);
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), new FilterChoices(TemplateAnswers.CHOICES.People, TemplateAnswers.CHOICES.Teams, [], [], [], [], [], null));
        IRenderedComponent<RulePage> page = ShowNewRule();
        page.Find("#rule-conditions").Click();
        page.Find("#rule-filter-add").Click();
        foreach (FilterField field in new[] { FilterField.AssigneeTeam, FilterField.Assignee })
        {
            page.Find("#rule-filter-0-field").Change($"{Array.IndexOf(IN_PROJECT, field)}");
            page.Find("#rule-filter-0-values-button").Click();
            string next = field == FilterField.Assignee ? DefaultServerAnswers.HUDA.Name : "Art";
            string none = (code, field) switch
            {
                ("en", FilterField.Assignee) => "Nobody",
                ("en", _) => "None",
                (_, FilterField.Assignee) => "لا أحد",
                _ => "بلا فريق",
            };
            Assert.Equal([offered, code == "en" ? "المطبعة (role)" : "المطبعة (دور)", none, next], page.FindAll("#rule-filter-0-values-menu [role=option]").Select(item => Plain(item.TextContent).Trim()));
            page.Find("#rule-filter-0-values-button").Click();
        }

        page.Find("#rule-filter-0-values-button").Click();
        page.Find("#rule-filter-0-values-menu [role=option]").Click();
        Assert.Contains(says, Words(page.Find("#rule-conditions")), StringComparison.Ordinal);
        AssertFitsAPhone(page);
        page.Find("#rule-filter-0-operator").Change("1");
        Assert.Contains(denies, Words(page.Find("#rule-conditions")), StringComparison.Ordinal);
        Assert.All(Server.Sent<ISearchService, SearchNameForm>(service => service.NameAsync(default!, default)), asked => Assert.All(asked.MoreFilters, filter => Assert.True(FilterRules.IsValid(filter))));
        page.Find("#rule-name").Change("Send on");
        page.Find("#rule-trigger").Click();
        page.Find("#rule-choice-RuleTriggerKindAddedToProjectAny").Click();
        page.Find("#rule-action-0").Click();
        page.Find("#rule-choice-RuleActionKindRemoveFromProject").Click();
        page.Find("#rule-builder").Submit();

        TemplateRuleForm sent = Assert.Single(Server.Sent<IProjectTemplatePartService, TemplateRuleForm>(service => service.SaveRuleAsync(default!, default)));
        Assert.Equal([FilterValues.OfRole(TemplateAnswers.DESIGNER)], Assert.Single(sent.Rule.Conditions!.Conditions).Values);
    }

    [Theory]
    [InlineData("en", "Arrives closed in each new project, with a link of its own", "Offered on the Intake of the project's team once it opens", "Art intake", "Designer (role) intake", "Only a team can take what a form sends.", "Once saved, it sends elsewhere and is no longer offered.")]
    [InlineData("ar", "يصل مغلقًا إلى كل مشروع جديد، وبرابط خاص به", "يُعرض ضمن طلبات فريق المشروع عند فتحه", "طلبات فريق Art", "طلبات فريق Designer (دور)", "لا يستقبل ما يُرسله النموذج إلا فريق.", "بعد الحفظ يُرسل إلى مكان آخر ولا يعود معروضًا.")]
    public void A_form_of_the_template_sends_to_a_role_and_keeps_whether_it_is_offered(string code, string closed, string offered, string team, string role, string hint, string ends)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowForm();
        Assert.Equal(closed, page.Find("#form-is-open").TextContent);
        page.Find("#form-settings").Click();
        Assert.Empty(page.FindAll("#form-visit, #form-audience, #form-copy-link"));
        Assert.Equal(offered, page.Find("#form-offer-state").TextContent);

        Pick(page, ("form-target", team));
        Assert.Equal(ends, page.Find("#form-offer-state").TextContent);
        Pick(page, ("form-target", role));
        Assert.StartsWith(hint, page.Find("#form-target-role").TextContent, StringComparison.Ordinal);
        Assert.StartsWith(offered, page.Find("#form-offer-state").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(page);
        page.Find("#form-offer").Click();
        page.Find("#form-builder").Submit();

        TemplatePartSwitchForm switched = Assert.Single(Server.Sent<IProjectTemplatePartService, TemplatePartSwitchForm>(service => service.SwitchPartAsync(default!, default)));
        Assert.Equal((TemplateAnswers.BANNER, false), (switched.PartId, switched.IsOn));
        TemplateFormContentForm sent = Assert.Single(Server.Sent<IProjectTemplatePartService, TemplateFormContentForm>(service => service.SaveFormAsync(default!, default)));
        Assert.Equal((4, (long?)TemplateAnswers.DESIGNER), (sent.Version, sent.Content.Target.RoleId));
    }

    [Theory]
    [InlineData("en", "Omar saved this form")]
    [InlineData("ar", "حُفظ هذا النموذج بواسطة Omar")]
    public void Someone_elses_save_of_a_form_is_asked_about_before_it_is_replaced(string code, string who)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowForm();
        page.Find("#form-name").Change("Mine");
        Server.Refuse<IProjectTemplatePartService>(service => service.SaveFormAsync(default!, default), Refusal.TemplatePartSavedMeanwhile);
        _form = _form with { Version = 5, LastSave = new LastSave("Omar", TemplateAnswers.CHANGED) };

        page.Find("#form-builder").Submit();
        Assert.StartsWith(who, Flat(page.Find("#form-saved-meanwhile span").TextContent), StringComparison.Ordinal);
        Server.Answer<IProjectTemplatePartService, int>(service => service.SaveFormAsync(default!, default), 6);
        page.Find("#save-mine").Click();

        Assert.Equal([(4, "Mine"), (5, "Mine")],
            Server.Sent<IProjectTemplatePartService, TemplateFormContentForm>(service => service.SaveFormAsync(default!, default)).Select(form => (form.Version, form.Content.Name)));
        Assert.Empty(page.FindAll("#form-saved-meanwhile"));
    }

    [Theory]
    [InlineData("en", "Designer (role)")]
    [InlineData("ar", "Designer (دور)")]
    public void A_task_template_of_the_template_gives_its_task_to_a_role(string code, string role)
    {
        UseLanguage(code);
        TaskTemplateDetail trailer = TaskTemplateAnswers.Trailer();
        Server.Answer<ITaskTemplateService, TaskTemplateDetail>(service => service.GetTemplateAsync(0, default),
            trailer with { Project = TaskTemplateAnswers.PROJECT with { Id = 0 }, Own = new TemplateOwnLists(TemplateAnswers.RELEASE, TemplateAnswers.CHOICES.Roles, [], []) });
        Server.Answer<ITaskTemplateService, IReadOnlyList<TeamChoice>>(service => service.GetAssigneeChoicesAsync(default), TaskTemplateAnswers.TEAMS);
        Server.Answer<ITaskTemplateService>(service => service.ChangeTemplateAsync(default!, default));
        IRenderedComponent<TaskTemplatePage> page = Render<TaskTemplatePage>(parameters => parameters
            .Add(template => template.ProjectTemplateId, TemplateAnswers.RELEASE).Add(template => template.TemplateId, TaskTemplateAnswers.TRAILER));

        Pick(page, ("template-task-assignee", role));
        page.Find("#task-template-form").Submit();

        TaskTemplateForm sent = Assert.Single(Server.Sent<ITaskTemplateService, TaskTemplateForm>(service => service.ChangeTemplateAsync(default!, default)));
        Assert.Equal(TemplateAssignee.Role(TemplateAnswers.DESIGNER), sent.Tasks[0].Assignee);
        AssertFitsAPhone(page);
    }

    private static TemplateFormDetail FormWith(FormTarget target, bool isOffered)
    {
        FormBuilderView form = new(TemplateAnswers.BANNER, new FormProject(0, "إصدار", "Art", IsTakingAnswers: true) { TeamId = DefaultServerAnswers.ART }, "Banner request", string.Empty, string.Empty,
            FormAudience.Nobody, [new FormQuestionView(1, FormQuestionKind.ShortText, FormAnswerPlace.Name, "What do you need?", string.Empty, IsRequired: true)], "When do you need it?")
        {
            Target = target,
            IsOffered = isOffered,
            CanBeOffered = target.CanBeOffered,
            Teams = TemplateAnswers.CHOICES.Teams,
            Roles = TemplateAnswers.CHOICES.Roles,
        };
        return new TemplateFormDetail(TemplateAnswers.RELEASE, form, FormContentForm.From(form), 4, new LastSave("Sara", TemplateAnswers.CHANGED));
    }

    private static IEnumerable<string> NamesIn(IRenderedComponent<ProjectTemplatePage> page, string list) => page.FindAll($"#{list} a.row-link").Select(link => link.TextContent.Trim());

    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty);

    private static void Pick<TPage>(IRenderedComponent<TPage> page, (string Id, string Name) choice)
        where TPage : IComponent
    {
        page.Find($"#{choice.Id}").Click();
        page.FindAll($"#{choice.Id}-options .picker-option").Single(option => Plain(option.TextContent).Trim() == choice.Name).Click();
    }

    private static string Words(IElement element) => Flat(Plain(element.TextContent));

    private IRenderedComponent<RulePage> ShowNewRule() => Render<RulePage>(parameters => parameters.Add(rule => rule.TemplateId, TemplateAnswers.RELEASE));

    private IRenderedComponent<ProjectTemplatePage> ShowTemplate() => Render<ProjectTemplatePage>(parameters => parameters.Add(page => page.TemplateId, TemplateAnswers.RELEASE));

    private IRenderedComponent<FormBuilderPage> ShowForm() =>
        Render<FormBuilderPage>(parameters => parameters.Add(form => form.TemplateId, TemplateAnswers.RELEASE).Add(form => form.FormId, TemplateAnswers.BANNER));
}
