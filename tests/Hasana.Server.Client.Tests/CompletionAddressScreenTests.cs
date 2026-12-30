using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Views;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What of a project's address says which tasks it shows by their completion, and whether the closed ones are grouped.</summary>
public sealed class CompletionAddressScreenTests : ProjectPageContextBase
{
    private const int OWN_WINDOW = 14;

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    private string Query => new Uri(Navigation.Uri).Query;

    public CompletionAddressScreenTests()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL);
        Server.Answer<IProjectService, ProjectQuery, ProjectDetail>(service => service.GetProjectAsync(default!, default), query => DefaultServerAnswers.LAUNCH_DETAIL with
        {
            Filter = query.Filter ?? TaskFilter.All,
            WindowDays = query.WindowDays ?? OWN_WINDOW,
            Since = query.Since,
            OwnWindowDays = OWN_WINDOW,
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("?view=board")]
    public async Task Filter_window_and_group_are_written_to_the_address_which_opens_the_page_the_same(string layout)
    {
        Navigation.NavigateTo(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH) + layout);
        IRenderedComponent<IComponent> page = Show();
        page.Find("#show-tasks-button").Click();
        page.Find("#task-filter-CompletedOnly").Change(true);
        page.Find("#completion-window-days-30").Change(true);
        page.Find("#group-done").Change(true);

        Assert.Contains("show=CompletedOnly", Query);
        Assert.Contains("days=30", Query);
        Assert.Contains("group=done", Query);

        await DisposeComponentsAsync();
        page = Show();

        ProjectQuery sent = ProjectLoads()[^1];
        Assert.Equal((TaskFilter.CompletedOnly, 30), (sent.Filter, sent.WindowDays));
        page.Find("#show-tasks-button").Click();
        Assert.True(page.Find("#group-done").HasAttribute("checked"));
    }

    [Fact]
    public void A_link_shows_the_tasks_completed_since_its_day()
    {
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?show=CompletedOnly&since=2026-11-02");

        Show();

        Assert.Equal((TaskFilter.CompletedOnly, new DateOnly(2026, 11, 2)), (ProjectLoads()[^1].Filter, ProjectLoads()[^1].Since));
    }

    [Fact]
    public void An_address_with_values_nobody_can_read_opens_the_project_as_it_is()
    {
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?show=Nothing&days=-3&since=soon&group=all");

        Show();

        ProjectQuery sent = ProjectLoads()[^1];
        Assert.Equal((null, null, null), (sent.Filter, sent.WindowDays, sent.Since));
    }

    [Fact]
    public async Task Going_back_to_what_the_project_shows_anyway_holds_over_a_default_that_holds_something_else()
    {
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default),
            new PageDefault(new SavedViewSummary(1, "Default", true, new SavedViewSettings { CompletionFilter = TaskFilter.CompletedOnly, WindowDays = 30, IsDoneGrouped = true }), true));
        IRenderedComponent<IComponent> page = Show();
        Assert.Contains("show=CompletedOnly", Query);
        page.Find("#show-tasks-button").Click();
        page.Find("#completion-window-days-14").Change(true);
        page.Find("#task-filter-All").Change(true);
        page.Find("#group-done").Change(false);

        await DisposeComponentsAsync();
        page = Show();

        ProjectQuery sent = ProjectLoads()[^1];
        Assert.Equal((TaskFilter.All, OWN_WINDOW), (sent.Filter ?? TaskFilter.All, sent.WindowDays));
        page.Find("#show-tasks-button").Click();
        Assert.False(page.Find("#group-done").HasAttribute("checked"));
        OpenViewMenu(page);
        page.Find("#reset-default").Click();
        Assert.Contains("show=CompletedOnly", Query);
        Assert.Contains("days=30", Query);
        Assert.Contains("group=done", Query);
    }

    [Fact]
    public void Another_layout_and_the_Overview_and_back_keep_which_tasks_show()
    {
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?show=CompletedOnly&days=30&group=done");
        IRenderedComponent<IComponent> page = Show();

        Navigation.NavigateTo(page.Find("#view-overview").GetAttribute("href")!);
        Navigation.NavigateTo(page.Find("#view-board").GetAttribute("href")!);

        Assert.Equal("?view=board&show=CompletedOnly&days=30&group=done", Query);
        ProjectQuery sent = ProjectLoads()[^1];
        Assert.Equal((ViewLayout.Board, TaskFilter.CompletedOnly, 30), (sent.Layout, sent.Filter, sent.WindowDays));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?task=22")]
    public void A_link_that_names_nothing_followed_on_the_open_project_shows_the_default_again(string link)
    {
        AnswerDefault(new SavedViewSettings { CompletionFilter = TaskFilter.CompletedOnly, WindowDays = 30, IsDoneGrouped = true, Sort = TaskSort.DueDate });
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?view=board&show=All");
        IRenderedComponent<IComponent> page = Show();

        Navigation.NavigateTo(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH) + link);

        ProjectQuery sent = ProjectLoads()[^1];
        Assert.Equal((ViewLayout.List, TaskFilter.CompletedOnly, 30, TaskSort.DueDate), (sent.Layout, sent.Filter, sent.WindowDays, sent.Sort));
        Assert.Contains("group=done", Query);
        OpenViewMenu(page);
        Assert.Empty(page.FindAll("#reset-default"));
    }

    [Fact]
    public void Opening_a_task_and_clearing_the_last_filter_keep_the_view_over_a_default_that_holds_another()
    {
        AnswerDefault(new SavedViewSettings { Layout = ViewLayout.Board, Where = ReadyFilters.Of(ReadyFilter.Late) });
        IRenderedComponent<ProjectPage> page = Show();
        Navigation.NavigateTo(page.Find("#view-list").GetAttribute("href")!);
        Assert.Contains("filter=", Query);

        page.InvokeAsync(() => page.FindComponent<FilterBar>().Instance.TextChanged.InvokeAsync(null));
        Assert.Equal("?view=list", Query);
        page.Find($"#task-{DefaultServerAnswers.SETUP_TASK}").Click();

        ProjectQuery sent = ProjectLoads()[^1];
        Assert.Equal((ViewLayout.List, null), (sent.Layout, sent.Where));
        Assert.Equal("true", page.Find("#view-list").GetAttribute("aria-selected"));
    }

    [Fact]
    public void A_Backlog_keeps_a_picked_filter_through_the_Calendar_whose_own_it_is()
    {
        AnswerBacklog();
        IRenderedComponent<IComponent> page = Show();
        page.Find("#show-tasks-button").Click();
        page.Find("#task-filter-Incomplete").Change(true);

        Navigation.NavigateTo(page.Find("#view-calendar").GetAttribute("href")!);
        Navigation.NavigateTo(page.Find("#view-list").GetAttribute("href")!);

        Assert.Equal((ViewLayout.List, TaskFilter.Incomplete), (ProjectLoads()[^1].Layout, ProjectLoads()[^1].Filter));
        Assert.Contains("show=Incomplete", Query);
    }

    [Fact]
    public void The_Calendar_of_a_Backlog_is_no_change_of_a_default_with_the_filter_the_Calendar_has_anyway()
    {
        AnswerBacklog();
        AnswerDefault(new SavedViewSettings { CompletionFilter = TaskFilter.Incomplete });
        IRenderedComponent<IComponent> page = Show();

        Navigation.NavigateTo(page.Find("#view-calendar").GetAttribute("href")!);

        Assert.DoesNotContain("has-changes", page.Find("#view-menu-toggle").ClassList);
    }

    [Fact]
    public void The_projects_own_window_picked_after_a_link_with_another_is_no_change()
    {
        AnswerDefault(new SavedViewSettings { CompletionFilter = TaskFilter.CompletedOnly });
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?show=CompletedOnly&days=30");
        IRenderedComponent<IComponent> page = Show();
        Assert.Contains("has-changes", page.Find("#view-menu-toggle").ClassList);
        page.Find("#show-tasks-button").Click();

        page.Find($"#completion-window-days-{OWN_WINDOW}").Change(true);

        Assert.DoesNotContain("has-changes", page.Find("#view-menu-toggle").ClassList);
    }

    [Fact]
    public void A_default_of_the_projects_own_window_opens_as_no_change()
    {
        AnswerDefault(new SavedViewSettings { CompletionFilter = TaskFilter.CompletedOnly, WindowDays = OWN_WINDOW });
        Navigation.NavigateTo(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH));

        IRenderedComponent<IComponent> page = Show();

        Assert.DoesNotContain("has-changes", page.Find("#view-menu-toggle").ClassList);
    }

    private void AnswerDefault(SavedViewSettings settings) =>
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default), new PageDefault(new SavedViewSummary(1, "Default", true, settings), true));

    private void AnswerBacklog() =>
        Server.Answer<IProjectService, ProjectQuery, ProjectDetail>(service => service.GetProjectAsync(default!, default), query => DefaultServerAnswers.LAUNCH_DETAIL with
        {
            Kind = ProjectKind.Backlog,
            Filter = query.Filter ?? Project.DefaultFilterOf(ProjectKind.Backlog, query.Layout),
            WindowDays = query.WindowDays ?? OWN_WINDOW,
            OwnWindowDays = OWN_WINDOW,
        });
}
