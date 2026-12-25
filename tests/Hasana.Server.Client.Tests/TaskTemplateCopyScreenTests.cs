using Bunit;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Copying a Task template to another project, and saving a task as one from its pane.</summary>
public sealed class TaskTemplateCopyScreenTests : LocalisedContextBase
{
    private const long COPY = 95;

    private readonly StubBrowserElements _elements = new();

    public TaskTemplateCopyScreenTests()
    {
        TemplateAnswers.LetWorkOnProjects(Server);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<ITaskTemplateService, TaskTemplateDetail>(service => service.GetTemplateAsync(0, default), TaskTemplateAnswers.Trailer() with { CanChange = false, LastChange = null });
        Server.Answer<ITaskTemplateService, SavedTaskTemplate>(service => service.CopyTemplateAsync(default!, default), new SavedTaskTemplate(COPY, TemplateLeftOut.NONE));
        Server.Answer<ITaskTemplateService, SavedTaskTemplate>(service => service.SaveTaskAsTemplateAsync(default!, default), new SavedTaskTemplate(COPY, TemplateLeftOut.NONE));
    }

    [Theory]
    [InlineData("en", "Copy to project", "Project", "Choose a project", "Copy template")]
    [InlineData("ar", "نسخ إلى مشروع", "المشروع", "اختر مشروعًا", "نسخ القالب")]
    public void A_reader_copies_a_template_to_a_project_of_theirs_and_it_opens(string code, string title, string project, string choose, string submit)
    {
        UseLanguage(code);
        IRenderedComponent<TaskTemplatePage> page = ShowTemplate();
        Assert.Equal((title, project, submit),
            (page.Find("#copy-task-template-open").TextContent.Trim(), page.Find("#copy-task-template-form label .label").TextContent, page.Find("#copy-task-template-form button[type=submit]").TextContent.Trim()));
        Assert.Equal([choose, "أفكار"], page.FindAll("#copy-task-template-project option").Select(option => option.TextContent));
        AssertFitsAPhone(page);

        page.Find("#copy-task-template-project").Change("1");
        page.Find("#copy-task-template-form").Submit();

        CopyTaskTemplateForm sent = Assert.Single(Server.Sent<ITaskTemplateService, CopyTaskTemplateForm>(service => service.CopyTemplateAsync(default!, default)));
        Assert.Equal((TaskTemplateAnswers.TRAILER, DefaultServerAnswers.IDEAS), (sent.TemplateId, sent.ProjectId));
        AssertAt(ProjectLink.TaskTemplatePathOf(DefaultServerAnswers.IDEAS, COPY));
    }

    [Theory]
    [InlineData("en", "The template was saved without these", "No longer milestones, because a Backlog has none: Beta", "1 private project was left out", "Open template")]
    [InlineData("ar", "حُفظ القالب من دون ما يلي", "لم تعد معالم لأن قائمة الأعمال المؤجلة لا معالم فيها: Beta", "استُبعد مشروع خاص واحد", "فتح القالب")]
    public void What_the_copy_lacks_is_told_before_it_opens(string code, string title, string milestones, string privateProjects, string open)
    {
        UseLanguage(code);
        Server.Answer<ITaskTemplateService, SavedTaskTemplate>(service => service.CopyTemplateAsync(default!, default), new SavedTaskTemplate(COPY, TemplateLeftOut.NONE with { Milestones = ["Beta"], PrivateProjectCount = 1 }));
        IRenderedComponent<TaskTemplatePage> page = ShowTemplate();
        string before = Services.GetRequiredService<NavigationManager>().Uri;
        page.Find("#copy-task-template-project").Change("1");

        page.Find("#copy-task-template-form").Submit();

        Assert.Equal(title, page.Find("#copy-left-out-title").TextContent);
        Assert.Equal([milestones, privateProjects], page.FindAll("#copy-left-out-parts li").Select(part => part.TextContent));
        Assert.Equal(("copy-left-out", before), (_elements.OpenedDialogs[^1], Services.GetRequiredService<NavigationManager>().Uri));
        Assert.Equal(open, page.Find("#copy-left-out-open-made").TextContent.Trim());
        page.Find("#copy-left-out-open-made").Click();
        AssertAt(ProjectLink.TaskTemplatePathOf(DefaultServerAnswers.IDEAS, COPY));
    }

    [Theory]
    [InlineData("en", "Save as template", "Template name", "The template takes the task with all its subtasks, as open work.")]
    [InlineData("ar", "حفظ كقالب", "اسم القالب", "يأخذ القالب المهمة مع كل مهامها الفرعية كعمل مفتوح.")]
    public void A_task_is_saved_as_a_template_of_the_project_it_was_opened_from_or_another_of_its_own(string code, string title, string name, string hint)
    {
        UseLanguage(code);
        ShowIn(new TaskHomeView(DefaultServerAnswers.IDEAS, "أفكار", null, null, true), new TaskHomeView(DefaultServerAnswers.LAUNCH, "Launch", null, null, true), new TaskHomeView(7, "Theirs", null, null, false));
        IRenderedComponent<TaskPane> pane = OpenMenu();

        Assert.Equal((title, name), (pane.Find("#save-task-as-template-open").TextContent.Trim(), pane.Find("#save-task-as-template-form label").TextContent.Trim()));
        Assert.StartsWith(hint, pane.Find("#save-task-as-template-hint").TextContent, StringComparison.Ordinal);
        Assert.Equal("Set up the rig", pane.Find("#save-task-as-template-name").GetAttribute("value"));
        Assert.Equal(["أفكار", "Launch"], pane.FindAll("#save-task-as-template-project option").Select(option => option.TextContent));
        AssertFitsAPhone(pane);
        pane.Find("#save-task-as-template-name").Change("Rig");
        pane.Find("#save-task-as-template-form").Submit();

        TaskAsTemplateForm sent = Assert.Single(Server.Sent<ITaskTemplateService, TaskAsTemplateForm>(service => service.SaveTaskAsTemplateAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.SETUP_TASK, DefaultServerAnswers.LAUNCH, "Rig"), (sent.TaskId, sent.ProjectId, sent.Name));
        AssertAt(ProjectLink.TaskTemplatePathOf(DefaultServerAnswers.LAUNCH, COPY));
    }

    [Fact]
    public void A_task_in_one_project_asks_for_no_project_and_a_reader_saves_none()
    {
        ShowIn(new TaskHomeView(DefaultServerAnswers.LAUNCH, "Launch", null, null, true));
        Assert.Empty(OpenMenu().FindAll("#save-task-as-template-project"));

        ShowIn(new TaskHomeView(DefaultServerAnswers.LAUNCH, "Launch", null, null, false));
        Assert.Empty(OpenMenu().FindAll("#save-task-as-template"));
    }

    [Fact]
    public void What_the_saved_template_lacks_is_told_and_a_refusal_keeps_the_dialog()
    {
        ShowIn(new TaskHomeView(DefaultServerAnswers.LAUNCH, "Launch", null, null, true));
        Server.Refuse<ITaskTemplateService, SavedTaskTemplate>(service => service.SaveTaskAsTemplateAsync(default!, default), Refusal.TooManyTemplateSubtasks);
        IRenderedComponent<TaskPane> pane = OpenMenu();
        pane.Find("#save-task-as-template-form").Submit();
        Assert.Contains("at most 100 subtasks", pane.Find("#save-task-as-template-form").TextContent, StringComparison.Ordinal);

        Server.Answer<ITaskTemplateService, SavedTaskTemplate>(service => service.SaveTaskAsTemplateAsync(default!, default), new SavedTaskTemplate(COPY, TemplateLeftOut.NONE with { Files = ["brief.png"] }));
        pane.Find("#save-task-as-template-form").Submit();
        Assert.Equal("save-left-out", _elements.OpenedDialogs[^1]);

        pane.Find("#save-left-out-open-made").Click();
        AssertAt(ProjectLink.TaskTemplatePathOf(DefaultServerAnswers.LAUNCH, COPY));
    }

    private IRenderedComponent<TaskTemplatePage> ShowTemplate() => Render<TaskTemplatePage>(parameters => parameters
        .Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH)
        .Add(page => page.TemplateId, TaskTemplateAnswers.TRAILER));

    /// <summary>Has the task the pane shows live in the projects of <paramref name="homes" />.</summary>
    private void ShowIn(params TaskHomeView[] homes) =>
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { Homes = homes, CanDelete = true });

    /// <summary>The pane of the task opened from the project Launch, with its menu open.</summary>
    private IRenderedComponent<TaskPane> OpenMenu()
    {
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, DefaultServerAnswers.SETUP_TASK).Add(shown => shown.ProjectId, DefaultServerAnswers.LAUNCH));
        pane.Find("#task-actions-button").Click();
        return pane;
    }

    private void AssertAt(string path) => Assert.EndsWith(path, Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
}
