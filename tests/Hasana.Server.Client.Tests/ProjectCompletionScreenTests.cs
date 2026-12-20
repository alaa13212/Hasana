using Bunit;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectCompletionScreenTests : LocalisedContextBase
{
    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    public ProjectCompletionScreenTests()
    {
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DefaultServerAnswers.POSTED));
    }

    [Theory]
    [InlineData("en", "Completed", "This project is archived.", "Unarchive", "Reopen project")]
    [InlineData("ar", "مكتمل", "هذا المشروع مؤرشف.", "إلغاء الأرشفة", "إعادة فتح المشروع")]
    public void A_completed_archived_project_says_so_and_reopens_through_a_new_status_update(string code, string completed, string archived, string unarchive, string reopen)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { IsCompleted = true, IsArchived = true });

        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#project-actions-button").Click();

        Assert.Equal(completed, page.Find("#project-completed").TextContent);
        Assert.StartsWith(archived, page.Find("#project-archived").TextContent.Trim());
        Assert.Equal(unarchive, page.Find("#project-unarchive").TextContent);
        Assert.Equal(unarchive, page.Find("#project-archive").TextContent.Trim());
        Assert.Equal(reopen, page.Find("#project-completion").TextContent.Trim());
        Assert.Equal($"/projects/{DefaultServerAnswers.LAUNCH}/status-updates/new?value=OnTrack", page.Find("#project-completion").GetAttribute("href"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void An_open_Delivery_project_completes_through_a_Complete_update_and_archives_from_its_menu()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#project-actions-button").Click();

        Assert.Empty(page.FindAll("#project-completed, #project-archived"));
        Assert.Equal("Complete project", page.Find("#project-completion").TextContent.Trim());
        Assert.Equal($"/projects/{DefaultServerAnswers.LAUNCH}/status-updates/new?value=Complete", page.Find("#project-completion").GetAttribute("href"));
        page.Find("#project-archive").Click();
        ProjectArchiveForm sent = Assert.Single(Server.Sent<IProjectService, ProjectArchiveForm>(service => service.SetArchivedAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, true), (sent.ProjectId, sent.IsArchived));
    }

    [Fact]
    public void A_reader_who_may_not_change_the_project_and_a_Backlog_offer_no_completion()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { CanEdit = false, IsArchived = true });

        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#project-actions-button").Click();

        Assert.Empty(page.FindAll("#project-completion, #project-archive, #project-unarchive"));
        Assert.Single(page.FindAll("#project-archived"));

        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { Kind = ProjectKind.Backlog });
        IRenderedComponent<ProjectPage> backlog = Show();
        backlog.Find("#project-actions-button").Click();
        Assert.Empty(backlog.FindAll("#project-completion"));
        Assert.Single(backlog.FindAll("#project-archive"));
    }

    [Fact]
    public void The_composer_starts_with_the_value_the_address_names()
    {
        UseLanguage("en");
        Server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default), DefaultServerAnswers.NO_STATUS_UPDATES);
        Server.Answer<IStatusUpdateService, ProgressSnapshot>(service => service.GetProgressAsync(0, default), new ProgressSnapshot(2, 1, 0, 0, 0));
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.NewStatusUpdatePathOf(DefaultServerAnswers.LAUNCH, StatusUpdateValue.Complete));

        IRenderedComponent<StatusUpdateComposerPage> page = WaitUntilEditable(Render<StatusUpdateComposerPage>(parameters => parameters.Add(composer => composer.ProjectId, DefaultServerAnswers.LAUNCH)));

        Assert.True(page.Find("#status-update-value-Complete").HasAttribute("checked"));
        Assert.False(page.Find("#status-update-value-OnTrack").HasAttribute("checked"));
    }

    [Theory]
    [InlineData("en", "Active", "Archived", "No archived projects.")]
    [InlineData("ar", "النشطة", "المؤرشفة", "لا توجد مشاريع مؤرشفة.")]
    public void The_project_list_leaves_archived_projects_to_its_Archived_view(string code, string active, string archived, string none)
    {
        UseLanguage(code);
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default),
            [DefaultServerAnswers.PROJECTS[0], DefaultServerAnswers.PROJECTS[1] with { IsArchived = true, IsCompleted = true }]);

        IRenderedComponent<ProjectsPage> list = Render<ProjectsPage>();

        Assert.Equal((active, archived), (list.Find("#projects-active").TextContent, list.Find("#projects-archived").TextContent));
        Assert.Equal("page", list.Find("#projects-active").GetAttribute("aria-current"));
        Assert.Equal(["/projects/2"], list.FindAll("#projects li a.row-link").Select(link => link.GetAttribute("href")));
        Assert.Equal("/projects?archived=true", list.Find("#projects-archived").GetAttribute("href"));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/projects?archived=true");
        IRenderedComponent<ProjectsPage> archivedList = Render<ProjectsPage>();
        Assert.Equal(["/projects/1"], archivedList.FindAll("#projects li a.row-link").Select(link => link.GetAttribute("href")));
        Assert.Single(archivedList.FindAll("#projects li .project-completed"));
        AssertFitsAPhone(archivedList);

        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default), [DefaultServerAnswers.PROJECTS[0]]);
        IRenderedComponent<ProjectsPage> empty = Render<ProjectsPage>();
        Assert.Equal(none, empty.Find("p.text-muted").TextContent);
    }

    [Fact]
    public async Task An_archived_project_leaves_the_pinned_projects()
    {
        UseLanguage("en");
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default),
            [DefaultServerAnswers.PROJECTS[0] with { IsPinned = true, IsArchived = true }, DefaultServerAnswers.PROJECTS[1] with { IsPinned = true }]);

        await shell.InvokeAsync(() => Services.GetRequiredService<IPinnedProjects>().LoadAsync());

        Assert.Equal("projects/1", Assert.Single(shell.FindAll("#pinned-projects a")).GetAttribute("href"));
    }

    [Theory]
    [InlineData("en", "completed the project", "reopened the project")]
    [InlineData("ar", "أكمل المشروع", "أعاد فتح المشروع")]
    public void The_Project_activity_tells_completing_and_reopening(string code, string completedText, string reopenedText)
    {
        UseLanguage(code);
        ProjectActivityView completed = new(MONA, DefaultServerAnswers.POSTED, ProjectActivityKind.Completed, null, null);
        ProjectActivityView reopened = new(MONA, DefaultServerAnswers.POSTED.AddMinutes(1), ProjectActivityKind.Reopened, null, null);

        IRenderedComponent<ProjectActivityList> list = Render<ProjectActivityList>(parameters => parameters
            .Add(activity => activity.ProjectId, DefaultServerAnswers.LAUNCH)
            .Add(activity => activity.Latest, [reopened, completed]));

        Assert.Equal([$"Mona Al-Saud {reopenedText}", $"Mona Al-Saud {completedText}"], list.FindAll(".activity-text").Select(text => text.TextContent.Trim()));
    }

    private IRenderedComponent<ProjectPage> Show() =>
        Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));
}
