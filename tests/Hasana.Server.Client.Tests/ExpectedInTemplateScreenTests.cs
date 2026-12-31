using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What is expected on the tasks of a Task template, on its page.</summary>
public sealed class ExpectedInTemplateScreenTests : LocalisedContextBase
{
    private const long FIGMA = 31;
    private const long OLD = 33;
    private const string LIST = "#template-task-expected";
    private const string DIALOG = "#template-task-expected-item";

    private static readonly TeamSummary BRAND = new(5, "Brand", null, TeamRights.NONE);

    private static readonly ExpectedDeliverableView HERO = new(11, "Hero layout", "Desktop and phone", new DeliverableKindSummary(FIGMA, "Figma file", DeliverableCarries.Link, DeliverableIcon.Design), ExpectedApproverView.ASKER);

    /// <summary>One of a kind no longer offered, to approve by a team no longer offered.</summary>
    private static readonly ExpectedDeliverableView POSTER = new(12, string.Empty, string.Empty, new DeliverableKindSummary(OLD, "Poster", DeliverableCarries.File, DeliverableIcon.File), new ExpectedApproverView(ExpectedApprover.Team(6), "Print", null));

    private static readonly ExpectedDeliverableView NOTES = new(13, "Release notes", string.Empty, null, new ExpectedApproverView(ExpectedApprover.SOMEBODY, string.Empty, null));

    private readonly StubBrowserElements _elements = new();
    private TaskTemplateDetail _template = Expecting(HERO, POSTER, NOTES);

    public ExpectedInTemplateScreenTests()
    {
        TemplateAnswers.LetWorkOnProjects(Server);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<ITaskTemplateService, TaskTemplateDetail>(service => service.GetTemplateAsync(0, default), () => _template);
        Server.Answer<ITaskTemplateService, IReadOnlyList<TeamChoice>>(service => service.GetAssigneeChoicesAsync(default), TaskTemplateAnswers.TEAMS);
        Server.Answer<ITaskTemplateService>(service => service.ChangeTemplateAsync(default!, default));
        Server.Answer<ICustomFieldService, IReadOnlyList<CustomFieldSummary>>(service => service.GetProjectFieldsAsync(0, default), []);
        Server.Answer<ITagService, IReadOnlyList<ProjectTagView>>(service => service.GetProjectTagsAsync(0, default), []);
        Offer([]);
    }

    [Theory]
    [InlineData("en", "Deliverables", "Whoever asks for the task approves it|Print approves it|Whoever hands it over picks who approves it", "Edit Hero layout", "Remove Hero layout")]
    [InlineData("ar", "المُخرَجات", "بموافقة من يطلب المهمة|بموافقة Print|يختار من يسلّمه من يوافق عليه", "تعديل Hero layout", "إزالة Hero layout")]
    public void The_list_shows_on_the_page_of_whoever_changes_the_template_and_of_whoever_only_reads_it(string code, string heading, string approvers, string edit, string remove)
    {
        UseLanguage(code);
        IRenderedComponent<TaskTemplatePage> editor = Show();

        Assert.Equal(heading, editor.Find($"{LIST} > .label").TextContent);
        AssertListed(editor.Find(LIST));
        Assert.Equal((edit, remove), (Plain(editor.Find($"{LIST}-0-edit").GetAttribute("aria-label")!), Plain(editor.Find($"{LIST}-0-remove").GetAttribute("aria-label")!)));
        AssertFitsAPhone(editor);

        _template = _template with { CanChange = false, LastChange = null };
        IRenderedComponent<TaskTemplatePage> page = Show();

        Assert.Equal(heading, page.Find("#template-task dt").TextContent);
        AssertListed(page.Find($"#template-expected-{TaskTemplateAnswers.TASK}"));
        Assert.Empty(page.FindAll("#template-task button"));
        AssertFitsAPhone(page);

        void AssertListed(IElement list)
        {
            Assert.Equal(["Hero layout", "Poster", "Release notes"], list.QuerySelectorAll(".expected-name").Select(name => name.TextContent));
            Assert.Equal("Figma file · Desktop and phone", list.QuerySelector(".expected-detail")!.TextContent);
            Assert.Equal(approvers.Split('|'), list.QuerySelectorAll(".expected-approver").Select(line => Plain(line.TextContent)));
        }
    }

    [Theory]
    [InlineData("en", "Add an expected deliverable", "Whoever asks for the task", "Give it a name, or pick what kind it is.")]
    [InlineData("ar", "إضافة مُخرَج مطلوب", "من يطلب المهمة", "أعطه اسمًا أو اختر نوعه.")]
    public void One_is_added_in_a_dialog_outside_the_form_and_sent_with_the_template(string code, string title, string asker, string refused)
    {
        UseLanguage(code);
        _template = Expecting();
        IRenderedComponent<TaskTemplatePage> page = Show();
        Assert.Equal(title, page.Find($"{LIST}-add").TextContent.Trim());

        page.Find($"{LIST}-add").Click();
        Assert.Equal("template-task-expected-item", Assert.Single(_elements.OpenedDialogs));
        Assert.Empty(page.FindAll("#task-template-form form"));
        Assert.Equal(title, page.Find($"{DIALOG}-title").TextContent);
        Assert.Contains(asker, page.Find($"{DIALOG}-approver").TextContent, StringComparison.Ordinal);
        page.Find($"{DIALOG}-form").Submit();
        Assert.Equal(refused, page.Find($"{DIALOG}-name-refusal").TextContent.Trim());

        page.Find($"{DIALOG}-kind-{FIGMA}").Change(true);
        page.Find($"{DIALOG}-note").Change("Desktop");
        page.Find($"{DIALOG}-approver-asker").Change(true);
        page.Find($"{DIALOG}-form").Submit();
        Assert.Equal("Figma file", page.Find($"{LIST} .expected-name").TextContent);
        Assert.Equal("template-task-expected-add", _elements.FocusedIfLost[^1]);
        page.Find("#task-template-form").Submit();

        TemplateExpectedForm sent = Assert.Single(Sent().Tasks[0].Expected);
        Assert.Equal((null, FIGMA, "", "Desktop", ExpectedApprover.ASKER), (sent.Id, sent.KindId, sent.Name, sent.Note, sent.Approver));
    }

    [Fact]
    public void One_is_changed_and_removed_keeping_the_others_and_what_is_no_longer_offered()
    {
        IRenderedComponent<TaskTemplatePage> page = Show();
        page.Find($"{LIST}-1-edit").Click();
        Assert.True(page.Find($"{DIALOG}-kind-{OLD}").HasAttribute("checked"));
        Assert.Contains("Print", page.Find($"{DIALOG}-other").TextContent, StringComparison.Ordinal);
        page.Find($"{DIALOG}-name").Change("Banner");
        page.Find($"{DIALOG}-form").Submit();
        Assert.Equal("template-task-expected-1-edit", _elements.FocusedIfLost[^1]);

        page.Find($"{LIST}-0-remove").Click();
        Assert.Equal(["Banner", "Release notes"], page.FindAll($"{LIST} .expected-name").Select(name => name.TextContent));
        Assert.Equal("template-task-expected-add", _elements.Focused[^1]);
        page.Find("#task-template-form").Submit();

        Assert.Equal([(12L, OLD, "Banner", ExpectedApprover.Team(6)), (13L, null, "Release notes", ExpectedApprover.SOMEBODY)], Sent().Tasks[0].Expected.Select(item => (item.Id!.Value, item.KindId, item.Name, item.Approver!.Value)));
    }

    [Fact]
    public void Answers_the_dialog_did_not_send_change_nothing()
    {
        IRenderedComponent<TaskTemplatePage> page = Show();
        page.Find($"{LIST}-0-edit").Click();
        page.Find($"{DIALOG}-name").Change("Hero page");
        page.Find("#task-template-form").Submit();

        Assert.Equal(["Hero layout", "", "Release notes"], Sent().Tasks[0].Expected.Select(item => item.Name));
    }

    [Theory]
    [InlineData("en", "Teams|Roles", "Another person, team or role…", "Another person, team or role approves it", "Find a person, team or role", "Whoever has the role Designer approves it")]
    [InlineData("ar", "الفرق|الأدوار", "شخص أو فريق أو دور آخر…", "شخص أو فريق أو دور آخر يوافق عليه", "ابحث عن شخص أو فريق أو دور", "بموافقة صاحب دور Designer")]
    public void A_project_template_offers_its_roles_to_approve(string code, string groups, string face, string label, string find, string approver)
    {
        UseLanguage(code);
        _template = Expecting() with { Project = TaskTemplateAnswers.PROJECT with { Id = 0 }, Own = new TemplateOwnLists(TemplateAnswers.RELEASE, TemplateAnswers.CHOICES.Roles, [], []) };
        Offer(TemplateAnswers.CHOICES.Roles);
        IRenderedComponent<TaskTemplatePage> page = Render<TaskTemplatePage>(parameters => parameters
            .Add(template => template.ProjectTemplateId, TemplateAnswers.RELEASE).Add(template => template.TemplateId, TaskTemplateAnswers.TRAILER));

        page.Find($"{LIST}-add").Click();
        page.Find($"{DIALOG}-name").Change("Hero");
        Assert.Equal((face, label), (page.Find($"{DIALOG}-other").TextContent.Trim(), page.Find($"{DIALOG}-other").GetAttribute("aria-label")));
        page.Find($"{DIALOG}-other").Click();
        Assert.Contains(find, page.Find($"{DIALOG}-form").InnerHtml, StringComparison.Ordinal);
        Assert.All(groups.Split('|'), group => Assert.Contains(group, page.Find($"{DIALOG}-form").TextContent, StringComparison.Ordinal));
        page.Find($"{DIALOG}-other-option-2").Click();
        page.Find($"{DIALOG}-form").Submit();
        Assert.Equal(approver, Plain(page.Find($"{LIST} .expected-approver").TextContent));
        page.Find("#task-template-form").Submit();

        Assert.Equal(ExpectedApprover.Role(TemplateAnswers.DESIGNER), Assert.Single(Sent().Tasks[0].Expected).Approver);
    }

    [Theory]
    [InlineData("en", "Someone else…", "Omar Haddad can no longer approve it, so whoever hands it over picks who does.")]
    [InlineData("ar", "شخص آخر…", "لم يعد بإمكان Omar Haddad الموافقة عليه، لذا يختار من يسلّمه من يوافق عليه.")]
    public void An_approver_who_is_gone_is_marked_until_another_is_picked(string code, string face, string gone)
    {
        UseLanguage(code);
        _template = Expecting(HERO, NOTES with { Approver = new ExpectedApproverView(ExpectedApprover.Person(99), "Omar Haddad", "omar@example.com") { IsGone = true } });
        IRenderedComponent<TaskTemplatePage> page = Show();
        Assert.Contains("Omar Haddad", Assert.Single(page.FindAll($"{LIST} .is-gone")).TextContent, StringComparison.Ordinal);

        page.Find($"{LIST}-1-edit").Click();
        Assert.Equal(gone, Plain(page.Find($"{DIALOG}-approver-gone").TextContent));
        page.Find($"{DIALOG}-approver-asker").Change(true);
        Assert.Empty(page.FindAll($"{DIALOG}-approver-gone"));
        Assert.Equal(face, page.Find($"{DIALOG}-other").TextContent.Trim());
        page.Find($"{DIALOG}-form").Submit();

        Assert.Empty(page.FindAll($"{LIST} .is-gone"));
    }

    [Fact]
    public void Only_one_that_lost_its_kind_may_stay_without_a_name()
    {
        _template = Expecting(new ExpectedDeliverableView(11, string.Empty, string.Empty, null, null), NOTES);
        IRenderedComponent<TaskTemplatePage> page = Show();
        page.Find($"{LIST}-1-edit").Click();
        page.Find($"{DIALOG}-name").Change(string.Empty);
        page.Find($"{DIALOG}-form").Submit();
        Assert.NotEmpty(page.FindAll($"{DIALOG}-name-refusal"));

        page.Find($"{LIST}-0-edit").Click();
        page.Find($"{DIALOG}-note").Change("Three sizes");
        page.Find($"{DIALOG}-form").Submit();
        page.Find("#task-template-form").Submit();

        Assert.Equal([("", "Three sizes"), ("Release notes", "")], Sent().Tasks[0].Expected.Select(item => (item.Name, item.Note)));
    }

    [Fact]
    public void The_assignee_of_the_task_is_not_offered_to_approve()
    {
        _template = Expecting();
        IRenderedComponent<TaskTemplatePage> page = Show();
        page.Find("#template-subtask-1-details").Click();

        page.Find("#template-subtask-1-expected-add").Click();

        page.Find("#template-subtask-1-expected-item-other").Click();
        Assert.DoesNotContain(DefaultServerAnswers.HUDA.Name, page.Find("#template-subtask-1-expected-item-form").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "A task can have at most 20 expected deliverables.")]
    [InlineData("ar", "لا يمكن أن يزيد عدد المُخرَجات المطلوبة في المهمة على 20.")]
    public void A_full_list_says_so_in_place_of_its_button(string code, string words)
    {
        UseLanguage(code);
        _template = Expecting(Enumerable.Range(1, ExpectedDeliverable.MAX_PER_TASK).Select(number => new ExpectedDeliverableView(number, $"Frame {number}", string.Empty, null, null)).ToArray());

        IRenderedComponent<TaskTemplatePage> page = Show();

        Assert.Equal(words, page.Find($"{LIST}-full").TextContent);
        Assert.Empty(page.FindAll($"{LIST}-add"));
    }

    private static TaskTemplateDetail Expecting(params ExpectedDeliverableView[] items)
    {
        TaskTemplateDetail template = TaskTemplateAnswers.Trailer();
        return template with { Tasks = [template.Tasks[0] with { Expected = items }, .. template.Tasks.Skip(1)] };
    }

    /// <summary>Has the server offer one kind, Huda, the team Brand and <paramref name="roles" />.</summary>
    private void Offer(IReadOnlyList<FilterChoice> roles) => Server.Answer<ITaskTemplateService, ExpectedDeliverableOptions>(service => service.GetExpectedOptionsAsync(0, default),
        new ExpectedDeliverableOptions([new DeliverableKindView(FIGMA, 5, "Brand", "Figma file", DeliverableCarries.Link, "figma.com", DeliverableIcon.Design, IsOffered: true, IsBuiltIn: false)], [DefaultServerAnswers.HUDA], [BRAND]) { CanNameAsker = true, Roles = roles });

    private IRenderedComponent<TaskTemplatePage> Show() => Render<TaskTemplatePage>(parameters => parameters
        .Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH)
        .Add(page => page.TemplateId, TaskTemplateAnswers.TRAILER));

    private static string Plain(string text) => text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal);

    private TaskTemplateForm Sent() => Assert.Single(Server.Sent<ITaskTemplateService, TaskTemplateForm>(service => service.ChangeTemplateAsync(default!, default)));
}
