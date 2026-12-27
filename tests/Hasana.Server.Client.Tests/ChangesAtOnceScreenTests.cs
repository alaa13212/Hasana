using Bunit;
using Hasana.Application.Deletion;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>That what a person changes on a project's page shows before the server answers, and goes back with the reason when it is refused.</summary>
public sealed class ChangesAtOnceScreenTests : ProjectPageContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;
    private const long UPDATE = 31;

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public ChangesAtOnceScreenTests() => UseLanguage("en");

    [Theory]
    [InlineData("list", "#task-")]
    [InlineData("board", "#board-task-")]
    public void A_task_renamed_in_its_pane_is_renamed_beside_it_at_once_until_that_is_refused(string view, string prefix)
    {
        TaskCompletionSource<object?> renaming = Server.Hold<ITaskService>(service => service.RenameTaskAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowBesideTask(view);

        page.Find("#task-name").Change("Rig the horse");
        page.Find("#task-name-form").Submit();

        page.WaitForAssertion(() => Assert.Contains("Rig the horse", page.Find($"{prefix}{TASK}").TextContent, StringComparison.Ordinal));
        renaming.SetException(new RefusedException(Refusal.UnknownTask));
        page.WaitForAssertion(() => Assert.Contains("Set up the rig", page.Find($"{prefix}{TASK}").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void A_task_completed_in_its_pane_is_ticked_beside_it_at_once()
    {
        Server.Hold<ITaskService, StatusChangeResult>(service => service.SetStatusAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowBesideTask("list");
        Assert.DoesNotContain("task-done", page.Find($"#task-{TASK}").OuterHtml, StringComparison.Ordinal);

        page.Find("#pane-complete").Click();

        page.WaitForAssertion(() => Assert.Contains("task-done", page.Find($"#task-{TASK}").OuterHtml, StringComparison.Ordinal));
    }

    [Fact]
    public void A_task_ticked_beside_its_open_pane_is_done_there_at_once_until_that_is_refused()
    {
        TaskCompletionSource<StatusChangeResult> ticking = Server.Hold<ITaskService, StatusChangeResult>(service => service.SetStatusAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowBesideTask("list");
        string before = page.Find("#task-status-line").TextContent;

        page.Find($"#check-{TASK}").Click();

        page.WaitForAssertion(() => Assert.Contains("Done", page.Find("#task-status-line").TextContent, StringComparison.Ordinal));
        ticking.SetException(new RefusedException(Refusal.UnknownTask));
        page.WaitForAssertion(() => Assert.Equal(before, page.Find("#task-status-line").TextContent));
    }

    [Theory]
    [InlineData("list")]
    [InlineData("board")]
    public void A_new_section_stands_last_at_once_and_goes_when_it_is_refused(string view)
    {
        TaskCompletionSource<long> adding = Server.Hold<IProjectService, long>(service => service.AddSectionAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowAs(view);
        page.Find("#section-name").Change("Wrap up");

        page.Find("#add-section-form").Submit();

        Assert.Contains("Wrap up", page.Markup, StringComparison.Ordinal);
        adding.SetException(new RefusedException(Refusal.UnknownProject));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("[role=alert]")));
        Assert.DoesNotContain(page.FindAll("h2, h3"), heading => heading.TextContent.Contains("Wrap up", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("list")]
    [InlineData("board")]
    public void A_section_removed_goes_while_its_rules_are_looked_for_and_comes_back_when_some_use_it(string view)
    {
        TaskCompletionSource<RulesInUse> looking = Server.Hold<IRuleUseService, RulesInUse>(service => service.FindRulesUsingAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowAs(view);

        page.Find("#section-remove-31").Click();

        Assert.Empty(page.FindAll("#section-remove-31"));
        looking.SetResult(new RulesInUse([new RuleInUse(4, "Tag it", "Launch", HasToStop: true)], 0, 0));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#section-remove-31")));
        Assert.NotEmpty(page.FindAll("#section-rules-rules-4"));
        Assert.Empty(Server.Sent<IProjectService, RemoveSectionForm>(service => service.RemoveSectionAsync(default!, default)));
    }

    [Fact]
    public void A_status_update_deleted_leaves_the_Overview_at_once_and_comes_back_when_that_is_refused()
    {
        StatusUpdateView update = new(
            new StatusUpdateSummary(UPDATE, StatusUpdateValue.AtRisk, "Week two", MONA, DefaultServerAnswers.POSTED.AddDays(-1), false), DefaultServerAnswers.LAUNCH, true, "Rig", "<p>Rig</p>", "Next", "<p>Next</p>", null);
        Server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default), new StatusUpdateList(true, update, []));
        TaskCompletionSource<object?> deleting = Server.Hold<IStatusUpdateService>(service => service.DeleteAsync(0, default));
        IRenderedComponent<ProjectPage> page = ShowAs("overview");
        page.Find($"#status-update-actions-{UPDATE}-button").Click();

        page.Find($"#status-update-delete-{UPDATE}-confirm").Click();

        page.WaitForAssertion(() => Assert.Empty(page.FindAll($"#status-update-{UPDATE}")));
        deleting.SetException(new RefusedException(Refusal.UnknownStatusUpdate));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll($"#status-update-{UPDATE}")));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
    }

    [Fact]
    public void An_archived_project_says_so_at_once_and_takes_it_back_when_that_is_refused()
    {
        TaskCompletionSource<object?> archiving = Server.Hold<IProjectService>(service => service.SetArchivedAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowAs("list");
        page.Find("#project-actions-button").Click();

        page.Find("#project-archive").Click();

        Assert.NotEmpty(page.FindAll("#project-archived"));
        archiving.SetException(new RefusedException(Refusal.UnknownProject));
        page.WaitForAssertion(() => Assert.Empty(page.FindAll("#project-archived")));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
    }

    [Fact]
    public void A_deleted_task_says_so_in_its_pane_and_leaves_the_list_at_once()
    {
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { CanDelete = true });
        Server.Hold<IDeletionService>(service => service.DeleteTaskAsync(default, default));
        IRenderedComponent<ProjectPage> page = ShowBesideTask("list");
        page.Find("#task-actions-button").Click();

        page.Find("#delete-task-confirm").Click();

        page.WaitForAssertion(() => Assert.Empty(page.FindAll($"#task-{TASK}")));
        Assert.Equal("Deleting the task…", page.Find("#task-deleting").TextContent);
    }

    private IRenderedComponent<ProjectPage> ShowAs(string view)
    {
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?view={view}");
        return Show();
    }

    private IRenderedComponent<ProjectPage> ShowBesideTask(string view)
    {
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?view={view}&task={TASK}");
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#task-name")));
        return page;
    }
}
