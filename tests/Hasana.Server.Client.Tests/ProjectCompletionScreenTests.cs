using Bunit;
using Hasana.Application.Projects;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectCompletionScreenTests : ProjectPageContextBase
{

    [Theory]
    [InlineData("en", "Completed", "This project is archived.", "Unarchive", "Reopen project")]
    [InlineData("ar", "مكتمل", "هذا المشروع مؤرشف.", "إلغاء الأرشفة", "إعادة فتح المشروع")]
    public void A_completed_archived_project_says_so_and_reopens_from_its_menu(string code, string completed, string archived, string unarchive, string reopen)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { IsCompleted = true, IsArchived = true });

        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#project-actions-button").Click();

        Assert.Equal(completed, page.Find("#project-completed").TextContent);
        Assert.StartsWith(archived, page.Find("#project-archived").TextContent.Trim());
        Assert.Equal(unarchive, page.Find("#project-unarchive").TextContent);
        Assert.Equal(unarchive, page.Find("#project-archive").TextContent.Trim());
        Assert.Equal(reopen, page.Find("#project-reopen").TextContent.Trim());
        Assert.Equal("BUTTON", page.Find("#project-reopen").TagName);
        Assert.Empty(page.FindAll("#project-completion"));
        AssertFitsAPhone(page);

        page.Find("#project-reopen").Click();

        ProjectCompletionForm sent = Assert.Single(Server.Sent<IProjectService, ProjectCompletionForm>(service => service.SetCompletedAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, false), (sent.ProjectId, sent.IsCompleted));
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
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { CanEdit = false, IsArchived = true, IsCompleted = true });
        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#project-actions-button").Click();

        Assert.Empty(page.FindAll("#project-completion, #project-reopen, #project-archive, #project-unarchive"));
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
    [InlineData("en", 3, "3 open tasks stay open.")]
    [InlineData("en", 1, "1 open task stays open.")]
    [InlineData("ar", 3, "تبقى 3 مهام مفتوحة.")]
    public void The_composer_tells_how_many_open_tasks_stay_open_while_Complete_is_chosen(string code, int open, string told)
    {
        UseLanguage(code);
        Server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default), DefaultServerAnswers.NO_STATUS_UPDATES);
        Server.Answer<IStatusUpdateService, ProgressSnapshot>(service => service.GetProgressAsync(0, default), new ProgressSnapshot(open + 2, 2, 0, 0, 0));

        IRenderedComponent<StatusUpdateComposerPage> page = WaitUntilEditable(Render<StatusUpdateComposerPage>(parameters => parameters.Add(composer => composer.ProjectId, DefaultServerAnswers.LAUNCH)));
        Assert.Empty(page.FindAll("#status-update-open-tasks"));

        page.Find("#status-update-value-Complete").Change(true);
        Assert.Equal(told, page.Find("#status-update-open-tasks").TextContent);
        AssertFitsAPhone(page);

        page.Find("#status-update-value-OnTrack").Change(true);
        Assert.Empty(page.FindAll("#status-update-open-tasks"));
    }

    [Fact]
    public void The_composer_says_nothing_of_open_tasks_where_no_top_level_one_is()
    {
        Server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default), DefaultServerAnswers.NO_STATUS_UPDATES);
        Server.Answer<IStatusUpdateService, ProgressSnapshot>(service => service.GetProgressAsync(0, default), new ProgressSnapshot(2, 2, 0, 0, 0));
        IRenderedComponent<StatusUpdateComposerPage> page = WaitUntilEditable(Render<StatusUpdateComposerPage>(parameters => parameters.Add(composer => composer.ProjectId, DefaultServerAnswers.LAUNCH)));

        page.Find("#status-update-value-Complete").Change(true);

        Assert.True(page.Find("#status-update-value-Complete").HasAttribute("checked"));
        Assert.Empty(page.FindAll("#status-update-open-tasks"));
    }

    [Theory]
    [InlineData("en", "At risk", "No status yet", "No status since reopening", "No current status", "Status late")]
    [InlineData("ar", "معرّض للخطر", "لا حالة بعد", "لا حالة منذ إعادة الفتح", "لا حالة حاليًا", "تحديث الحالة متأخر")]
    public void The_header_of_an_open_Delivery_project_shows_its_status_or_the_lack_of_one_with_the_late_mark(string code, string atRisk, string none, string reopened, string notCurrent, string late)
    {
        UseLanguage(code);

        Assert.Equal((atRisk, late), HeaderStandingOf(new ProjectStatusReadout(StatusUpdateValue.AtRisk, IsLate: true)));
        Assert.Equal((none, late), HeaderStandingOf(new ProjectStatusReadout(null, IsLate: true)));
        Assert.Equal((reopened, null), HeaderStandingOf(new ProjectStatusReadout(null, Gap: StatusGap.SinceReopening)));
        Assert.Equal((notCurrent, null), HeaderStandingOf(new ProjectStatusReadout(null, Gap: StatusGap.NotCurrent)));

        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { Kind = ProjectKind.Backlog });
        Assert.Empty(Show().FindAll("#project-standing"));
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { IsCompleted = true, Status = new ProjectStatusReadout(StatusUpdateValue.Complete) });
        Assert.Empty(Show().FindAll("#project-standing"));
    }

    [Fact]
    public void Picking_a_status_on_the_Overview_shows_it_in_the_header_at_once()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { Status = new ProjectStatusReadout(StatusUpdateValue.AtRisk, IsLate: true) });
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with { Headline = DefaultServerAnswers.LAUNCH_HEADLINE });
        Server.Hold<IStatusUpdateService, long>(service => service.PostAsync(default!, default));
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH));
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#overview-status").Click();
        page.Find("#overview-status-option-0").Click();

        Assert.Equal("On track", page.Find("#project-standing").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "No status since reopening")]
    [InlineData("ar", "لا حالة منذ إعادة الفتح")]
    public void Reopening_from_the_menu_takes_Complete_off_the_Overview_at_once(string code, string none)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { IsCompleted = true, Status = new ProjectStatusReadout(StatusUpdateValue.Complete) });
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default),
            DefaultServerAnswers.LAUNCH_OVERVIEW with { Headline = DefaultServerAnswers.LAUNCH_HEADLINE with { IsCompleted = true, Status = new ProjectStatusReadout(StatusUpdateValue.Complete) } });
        Server.Hold<IProjectService>(service => service.SetCompletedAsync(default!, default));
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH));
        IRenderedComponent<ProjectPage> page = Show();
        Assert.NotNull(page.Find("#overview-status .headline-completed"));

        page.Find("#project-actions-button").Click();
        page.Find("#project-reopen").Click();

        Assert.Equal(none, page.Find("#overview-status").TextContent.Trim());
        Assert.Equal(none, page.Find(".page-head #project-standing").TextContent.Trim());
        Assert.Empty(page.FindAll("#project-completed"));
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
        Assert.Single(archivedList.FindAll("#projects li .headline-completed"));
        AssertFitsAPhone(archivedList);

        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default), [DefaultServerAnswers.PROJECTS[0]]);
        IRenderedComponent<ProjectsPage> empty = Render<ProjectsPage>();
        Assert.Equal(none, empty.Find("p.text-muted").TextContent);
    }

    [Theory]
    [InlineData("en", "completed the project", "reopened the project", "archived the project", "unarchived the project", "made the project")]
    [InlineData("ar", "أكمل المشروع", "أعاد فتح المشروع", "أرشف المشروع", "ألغى أرشفة المشروع", "أنشأ المشروع")]
    public void The_Project_activity_tells_making_completing_reopening_archiving_and_unarchiving(string code, string completedText, string reopenedText, string archivedText, string unarchivedText, string madeText)
    {
        UseLanguage(code);
        ProjectActivityKind[] kinds = [ProjectActivityKind.Unarchived, ProjectActivityKind.Archived, ProjectActivityKind.Reopened, ProjectActivityKind.Completed, ProjectActivityKind.Made];
        ProjectActivityView[] latest = kinds.Select((kind, index) => new ProjectActivityView(MONA.AsActor(), DefaultServerAnswers.POSTED.AddMinutes(-index), kind, null, null)).ToArray();

        IRenderedComponent<ProjectActivityList> list = Render<ProjectActivityList>(parameters => parameters
            .Add(activity => activity.ProjectId, DefaultServerAnswers.LAUNCH)
            .Add(activity => activity.Latest, latest));

        Assert.Equal([$"Mona Al-Saud {unarchivedText}", $"Mona Al-Saud {archivedText}", $"Mona Al-Saud {reopenedText}", $"Mona Al-Saud {completedText}", $"Mona Al-Saud {madeText}"],
            list.FindAll(".activity-text").Select(text => text.TextContent.Trim()));
    }

    /// <summary>The status, or the words for none, and the late mark in the header of an open Delivery project of which <paramref name="status" /> is read.</summary>
    private (string Status, string? Late) HeaderStandingOf(ProjectStatusReadout status)
    {
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { Status = status });
        IRenderedComponent<ProjectPage> page = Show();
        AssertFitsAPhone(page);
        return (page.Find(".page-head #project-standing :is(.status-badge, .text-muted)").TextContent, page.FindAll("#project-standing .status-late").SingleOrDefault()?.TextContent);
    }
}
