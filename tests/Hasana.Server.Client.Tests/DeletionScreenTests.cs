using Bunit;
using Hasana.Application.Deletion;
using Hasana.Application.People;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class DeletionScreenTests : LocalisedContextBase
{
    private static readonly SignedInPerson MEMBER = new(2, "Sara Al-Qahtani", false);
    private static readonly DateTimeOffset DELETED = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private static readonly PersonSummary MONA = new(7, "Mona Al-Saud", "mona@alnoor.example");

    public DeletionScreenTests()
    {
        ComponentFactories.AddStub<ProjectFields>();
        ComponentFactories.AddStub<ProjectTags>();
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DELETED));
    }

    [Theory]
    [InlineData("en", "Deleted items", "Task", "Restore", "Purge", "Nothing is deleted.")]
    [InlineData("ar", "العناصر المحذوفة", "مهمة", "استعادة", "محو نهائي", "لا شيء محذوف.")]
    public void An_admin_restores_and_purges_what_is_deleted_in_their_language(string code, string title, string kind, string restore, string purge, string empty)
    {
        UseLanguage(code);
        Server.Answer<IDeletionService, IReadOnlyList<DeletedItem>>(service => service.GetDeletedAsync(default),
            [new DeletedItem(DeletedKind.Task, 21, "Set up the rig", "Launch", MONA, DELETED, DELETED.AddDays(30), false)]);
        IRenderedComponent<DeletedPage> page = Render<DeletedPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal(kind, page.Find("#deleted-Task-21 .badge").TextContent);
        Assert.Contains("Set up the rig", page.Find("#deleted-Task-21").TextContent, StringComparison.Ordinal);
        Assert.Equal(restore, page.Find("#restore-Task-21").TextContent.Trim());
        Assert.Equal(purge, page.Find("#purge-Task-21").TextContent.Trim());
        Server.Answer<IDeletionService, IReadOnlyList<DeletedItem>>(service => service.GetDeletedAsync(default), []);
        page.Find("#restore-Task-21").Click();

        DeletedItemForm sent = Assert.Single(Server.Sent<IDeletionService, DeletedItemForm>(service => service.RestoreAsync(default!, default)));
        Assert.Equal((DeletedKind.Task, 21L), (sent.Kind, sent.Id));
        Assert.Equal(empty, page.Find("p.text-muted").TextContent);
    }

    [Fact]
    public void Purging_asks_first_and_then_removes_the_item_for_good()
    {
        UseLanguage("en");
        Server.Answer<IDeletionService, IReadOnlyList<DeletedItem>>(service => service.GetDeletedAsync(default),
            [new DeletedItem(DeletedKind.Project, 3, "Launch", "Art", MONA, DELETED, DELETED.AddDays(30), false)]);
        IRenderedComponent<DeletedPage> page = Render<DeletedPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        page.Find("#purge-Project-3").Click();
        Assert.Empty(Server.CallsTo<IDeletionService>(service => service.PurgeAsync(default!, default)));
        page.Find("#purge-Project-3-confirm").Click();

        DeletedItemForm sent = Assert.Single(Server.Sent<IDeletionService, DeletedItemForm>(service => service.PurgeAsync(default!, default)));
        Assert.Equal((DeletedKind.Project, 3L), (sent.Kind, sent.Id));
    }

    [Fact]
    public void An_item_whose_project_or_task_is_deleted_says_so_and_cannot_be_restored_yet()
    {
        UseLanguage("en");
        Server.Answer<IDeletionService, IReadOnlyList<DeletedItem>>(service => service.GetDeletedAsync(default),
            [new DeletedItem(DeletedKind.Comment, 5, string.Empty, "Set up the rig", MONA, DELETED, DELETED.AddDays(30), true)]);

        IRenderedComponent<DeletedPage> page = Render<DeletedPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        Assert.True(page.Find("#restore-Comment-5").HasAttribute("disabled"));
        Assert.Contains("Restore that first", page.Find("#deleted-Comment-5").TextContent, StringComparison.Ordinal);
        Assert.Contains("Comment with files only", page.Find("#deleted-Comment-5").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_member_is_told_the_deleted_list_is_not_theirs()
    {
        UseLanguage("en");

        IRenderedComponent<DeletedPage> page = Render<DeletedPage>(parameters => parameters.AddCascadingValue(MEMBER));

        Assert.Equal("Only a workspace admin can do this.", page.Find("p").TextContent);
        Assert.Empty(page.FindAll("li"));
        Assert.Empty(Server.CallsTo<IDeletionService>(service => service.GetDeletedAsync(default)));
    }

    [Fact]
    public void The_deleted_list_fits_a_phone()
    {
        UseLanguage("en");
        Server.Answer<IDeletionService, IReadOnlyList<DeletedItem>>(service => service.GetDeletedAsync(default),
            [new DeletedItem(DeletedKind.Attachment, 9, "hero.png", "Set up the rig", MONA, DELETED, DELETED.AddDays(30), false)]);

        AssertFitsAPhone(Render<DeletedPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN)));
    }

    [Theory]
    [InlineData("en", "Delete task")]
    [InlineData("ar", "حذف المهمة")]
    public void Whoever_may_delete_a_task_confirms_before_it_goes(string code, string label)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { CanDelete = true });
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(item => item.TaskId, DefaultServerAnswers.SETUP_TASK));

        Assert.Equal(label, pane.Find("#delete-task").TextContent);
        Assert.Empty(Server.CallsTo<IDeletionService>(service => service.DeleteTaskAsync(0, default)));
        pane.Find("#delete-task-confirm").Click();

        Assert.Equal([DefaultServerAnswers.SETUP_TASK], Server.Sent<IDeletionService, long>(service => service.DeleteTaskAsync(0, default)));
    }

    [Fact]
    public void Someone_who_may_not_delete_a_task_is_offered_no_button()
    {
        UseLanguage("en");

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(item => item.TaskId, DefaultServerAnswers.SETUP_TASK));

        Assert.Empty(pane.FindAll("#delete-task"));
    }

    [Theory]
    [InlineData("en", "Delete project")]
    [InlineData("ar", "حذف المشروع")]
    public void Whoever_may_delete_a_project_confirms_before_it_goes_and_leaves_its_page(string code, string label)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { CanDelete = true });
        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));

        Assert.Equal(label, page.Find("#delete-project").TextContent);
        page.Find("#delete-project-confirm").Click();

        Assert.Equal([DefaultServerAnswers.LAUNCH], Server.Sent<IDeletionService, long>(service => service.DeleteProjectAsync(0, default)));
        Assert.EndsWith(ProjectsPage.ROUTE, Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void A_project_nobody_present_may_delete_has_no_button()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL);

        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));

        Assert.Empty(page.FindAll("#delete-project"));
    }
}
