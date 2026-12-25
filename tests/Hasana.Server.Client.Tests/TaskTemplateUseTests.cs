using Bunit;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.TaskTemplates;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Listing a project's Task templates, making one, and adding tasks from them.</summary>
public sealed class TaskTemplateUseTests : LocalisedContextBase
{
    private readonly StubBrowserElements _elements = new();
    private ProjectTaskTemplates _templates = TaskTemplateAnswers.TEMPLATES;

    public TaskTemplateUseTests()
    {
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<ITaskTemplateService, ProjectTaskTemplates>(service => service.GetTemplatesAsync(0, default), () => _templates);
        Server.Answer<ITaskTemplateService, long>(service => service.CreateTemplateAsync(default!, default), TaskTemplateAnswers.TRAILER);
        Server.Answer<ITaskTemplateService, TaskFromTemplate>(service => service.CreateTaskAsync(default!, default), new TaskFromTemplate(DefaultServerAnswers.REVIEW_TASK, TemplateLeftOut.NONE));
    }

    [Theory]
    [InlineData("en", "Task templates", "Create task template", "3 subtasks")]
    [InlineData("ar", "قوالب المهام", "إنشاء قالب مهمة", "3 مهام فرعية")]
    public void The_page_lists_the_templates_in_its_language(string code, string heading, string create, string subtasks)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectTaskTemplatesPage> page = ShowList();

        Assert.Equal((heading, create), (page.Find("h1").TextContent.Trim(), page.Find("#create-task-template-open").TextContent.Trim()));
        Assert.Equal(["مقطع دعائي", "Hire"], page.FindAll("#task-templates a").Select(link => link.TextContent));
        Assert.Contains("Cut the trailer", page.Find("#task-templates li").TextContent, StringComparison.Ordinal);
        Assert.Contains(subtasks, page.Find("#task-templates li").TextContent, StringComparison.Ordinal);
        Assert.Equal(ProjectLink.TaskTemplatePathOf(DefaultServerAnswers.LAUNCH, TaskTemplateAnswers.TRAILER), page.Find("#task-templates a").GetAttribute("href"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Making_a_template_opens_it()
    {
        IRenderedComponent<ProjectTaskTemplatesPage> page = ShowList();

        page.Find("#new-task-template-name").Change("Trailer");
        page.Find("#create-task-template-form").Submit();

        NewTaskTemplateForm sent = Assert.Single(Server.Sent<ITaskTemplateService, NewTaskTemplateForm>(service => service.CreateTemplateAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, "Trailer"), (sent.ProjectId, sent.Name));
        Assert.EndsWith(ProjectLink.TaskTemplatePathOf(DefaultServerAnswers.LAUNCH, TaskTemplateAnswers.TRAILER), Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "No task templates yet.")]
    [InlineData("ar", "لا توجد قوالب مهام بعد.")]
    public void A_reader_makes_none_and_an_empty_list_says_so(string code, string none)
    {
        UseLanguage(code);
        _templates = _templates with { CanChange = false, Templates = [] };

        IRenderedComponent<ProjectTaskTemplatesPage> page = ShowList();

        Assert.Empty(page.FindAll("#create-task-template-open"));
        Assert.Contains(none, page.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Add from a template, in no section", "Add from a template to \u2068Polish\u2069", "New task from \u2068مقطع دعائي\u2069")]
    [InlineData("ar", "إضافة من قالب، بلا قسم", "إضافة من قالب إلى \u2068Polish\u2069", "مهمة جديدة من \u2068مقطع دعائي\u2069")]
    public void A_section_offers_the_templates_and_the_task_lands_in_it_and_opens(string code, string add, string addToSection, string title)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowProject();
        Assert.Equal((add, addToSection), (page.Find("#quick-add-template-none-button").GetAttribute("aria-label"), page.Find("#quick-add-template-31-button").GetAttribute("aria-label")));
        Assert.NotEqual(add, page.Find("#add-task-template-button").GetAttribute("aria-label"));
        Assert.Empty(Server.CallsTo<ITaskTemplateService>(service => service.GetTemplatesAsync(0, default)));

        page.Find("#quick-add-template-31-button").Click();
        Assert.Equal(["مقطع دعائي", "Hire"], page.FindAll("#quick-add-template-31-menu button").Select(button => button.TextContent));
        page.Find($"#quick-add-template-31-{TaskTemplateAnswers.TRAILER}").Click();

        Assert.Equal((title, "Cut the trailer"), (page.Find("#quick-add-from-template-31-title").TextContent, page.Find("#quick-add-from-template-31-name").GetAttribute("value")));
        Assert.Equal(("quick-add-from-template-31", 1), (Assert.Single(_elements.OpenedDialogs), _elements.Selections));
        Assert.Empty(page.FindAll("#quick-add-template-31-menu"));

        page.Find("#quick-add-from-template-31-name").Change("Cut the winter trailer");
        page.Find("#quick-add-from-template-31-form").Submit();

        TaskFromTemplateForm sent = SentUse();
        Assert.Equal((TaskTemplateAnswers.TRAILER, "Cut the winter trailer", DefaultServerAnswers.SECTION), (sent.TemplateId, sent.Name, sent.SectionId));
        Assert.Single(page.FindAll("#task-pane"));
        Assert.Contains("task-row-open", page.Find($"#task-{DefaultServerAnswers.REVIEW_TASK}").ClassName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(ProjectLink.BOARD_VIEW)]
    public void The_add_button_offers_them_too_and_the_task_lands_in_no_section(string? view)
    {
        IRenderedComponent<ProjectPage> page = ShowProject(view);

        page.Find("#add-task-template-button").Click();
        page.Find($"#add-task-template-{TaskTemplateAnswers.HIRE}").Click();
        page.Find("#add-task-from-template-form").Submit();

        TaskFromTemplateForm sent = SentUse();
        Assert.Equal((TaskTemplateAnswers.HIRE, "Hire", null), (sent.TemplateId, sent.Name, sent.SectionId));
        Assert.Single(page.FindAll("#task-pane"));
    }

    [Theory]
    [InlineData("en", "The task was added without these", "Open task", "Not added to projects you can't change: Second",
        "Not added as followers because they are deactivated or can't read the project: Omar, سارة|Fields the project doesn't have, or has without the chosen option: Points|Tags the project doesn't have: Urgent|Files that are still being scanned or were blocked: brief.png|2 private projects were left out")]
    [InlineData("ar", "أُضيفت المهمة من دون ما يلي", "فتح المهمة", "لم تُضف إلى مشاريع لا يمكنك تعديلها: Second",
        "لم يُضافوا كمتابعين لأن حساباتهم معطّلة أو لا يمكنهم قراءة المشروع: Omar، سارة|حقول ليست في المشروع، أو ليس فيها الخيار المحدد: Points|وسوم ليست في المشروع: Urgent|ملفات ما زالت قيد الفحص أو حُظرت: brief.png|استُبعد مشروعان خاصان")]
    public void What_was_left_out_of_the_task_is_told_before_it_opens(string code, string title, string open, string projects, string others)
    {
        UseLanguage(code);
        TemplateLeftOut leftOut = TemplateLeftOut.NONE with { Projects = ["Second"], Followers = ["Omar", "سارة"], Fields = ["Points"], Tags = ["Urgent"], Files = ["brief.png"], PrivateProjectCount = 2 };
        Server.Answer<ITaskTemplateService, TaskFromTemplate>(service => service.CreateTaskAsync(default!, default), new TaskFromTemplate(DefaultServerAnswers.REVIEW_TASK, leftOut));
        IRenderedComponent<ProjectPage> page = ShowProject();
        page.Find("#add-task-template-button").Click();
        page.Find($"#add-task-template-{TaskTemplateAnswers.HIRE}").Click();

        page.Find("#add-task-from-template-form").Submit();

        Assert.Equal("add-task-from-template-left-out", _elements.OpenedDialogs[^1]);
        Assert.Equal((title, open), (page.Find("#add-task-from-template-left-out-title").TextContent, page.Find("#add-task-from-template-left-out-open-made").TextContent.Trim()));
        Assert.Equal([projects, .. others.Split('|')], page.FindAll("#add-task-from-template-left-out-parts li").Select(part => part.TextContent));
        Assert.Empty(page.FindAll("#task-pane"));
        AssertFitsAPhone(page);

        page.Find("#add-task-from-template-left-out-open-made").Click();
        Assert.Single(page.FindAll("#task-pane"));
    }

    [Fact]
    public void A_task_that_cannot_be_made_says_why_and_the_dialog_stays()
    {
        Server.Refuse<ITaskTemplateService, TaskFromTemplate>(service => service.CreateTaskAsync(default!, default), Refusal.UnknownTaskTemplate);
        IRenderedComponent<ProjectPage> page = ShowProject();
        page.Find("#add-task-template-button").Click();
        page.Find($"#add-task-template-{TaskTemplateAnswers.HIRE}").Click();

        page.Find("#add-task-from-template-form").Submit();

        Assert.Contains("This template was deleted", page.Find("#add-task-from-template-form").TextContent, StringComparison.Ordinal);
        Assert.Empty(_elements.ClosedDialogs);
        Assert.Empty(page.FindAll("#task-pane"));
    }

    [Theory]
    [InlineData("en", "No task templates yet.", "Task templates")]
    [InlineData("ar", "لا توجد قوالب مهام بعد.", "قوالب المهام")]
    public void The_menu_reads_the_templates_each_time_it_opens_and_leads_to_their_page(string code, string none, string all)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowProject();
        page.Find("#add-task-template-button").Click();
        page.Find("#add-task-template-button").Click();
        _templates = _templates with { Templates = [] };

        page.Find("#add-task-template-button").Click();

        Assert.Equal(none, page.Find("#add-task-template-none").TextContent);
        Assert.Equal((all, ProjectLink.TaskTemplatesPathOf(DefaultServerAnswers.LAUNCH)), (page.Find("#add-task-template-all").TextContent.Trim(), page.Find("#add-task-template-all").GetAttribute("href")));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void The_projects_menu_leads_to_its_Task_templates()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();

        page.Find("#project-actions-button").Click();

        Assert.Equal(ProjectLink.TaskTemplatesPathOf(DefaultServerAnswers.LAUNCH), page.Find("#project-task-templates").GetAttribute("href"));
    }

    private IRenderedComponent<ProjectTaskTemplatesPage> ShowList() => Render<ProjectTaskTemplatesPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));

    private IRenderedComponent<ProjectPage> ShowProject(string? view = null)
    {
        if (view is not null)
            Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH));

        return Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));
    }

    private TaskFromTemplateForm SentUse() => Assert.Single(Server.Sent<ITaskTemplateService, TaskFromTemplateForm>(service => service.CreateTaskAsync(default!, default)));
}
