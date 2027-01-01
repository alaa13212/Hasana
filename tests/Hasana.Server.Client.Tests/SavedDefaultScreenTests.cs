using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.SignIn;
using Hasana.Application.Views;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Views;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class SavedDefaultScreenTests : LocalisedContextBase
{
    private const long PROJECT = DefaultServerAnswers.LAUNCH;
    private const long TEAM = 1;

    private static readonly FilterGroup LATE = ReadyFilters.Of(ReadyFilter.Late);

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public SavedDefaultScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), new FilterChoices([], [], [], [], [], [], [], null));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_project_opens_on_its_default_board_with_its_filter_and_sort(string code)
    {
        UseLanguage(code);
        Serve(new SavedViewSettings { Layout = ViewLayout.Board, Where = LATE, Sort = TaskSort.DueDate, IsSortDescending = true, IsDoneGrouped = true });

        IRenderedComponent<ProjectPage> page = ShowProject();

        ProjectQuery sent = ProjectLoads()[^1];
        Assert.NotNull(sent.Where);
        Assert.Equal(TaskSort.DueDate, sent.Sort);
        Assert.True(sent.IsSortDescending);
        Assert.Contains("view=board", Navigation.Uri);
        Assert.Contains("filter=", Navigation.Uri);
        OpenViewMenu(page);
        Assert.Empty(page.FindAll("#save-default"));
        Assert.Empty(page.FindAll("#reset-default"));
    }

    [Fact]
    public void A_project_whose_default_is_Overview_opens_on_it()
    {
        Serve(new SavedViewSettings { Layout = ViewLayout.Overview });

        ShowProject();

        Assert.EndsWith($"?{ProjectLink.VIEW_QUERY}={ProjectLink.OVERVIEW_VIEW}", Navigation.Uri);
        Assert.True(Assert.Single(ProjectLoads()).IsHeaderOnly);
    }

    [Fact]
    public void Whoever_may_save_the_default_makes_Overview_the_opening_tab_from_the_Overview()
    {
        Serve(new SavedViewSettings());
        Navigation.NavigateTo(ProjectLink.OverviewPathOf(PROJECT));
        IRenderedComponent<ProjectPage> page = ShowProject();

        OpenViewMenu(page);
        page.Find("#save-default").Click();

        SaveDefaultForm form = Assert.Single(Server.Sent<ISavedViewService, SaveDefaultForm>(service => service.SaveDefaultAsync(default!, default)));
        Assert.Equal(ViewLayout.Overview, form.Settings.Layout);
    }

    [Fact]
    public void A_link_that_holds_a_filter_wins_over_the_default()
    {
        UseLanguage("en");
        Serve(new SavedViewSettings { Layout = ViewLayout.Board, Sort = TaskSort.DueDate });
        Navigation.NavigateTo(ProjectLink.PathOf(PROJECT).WithFilter(FilterAddress.Write(LATE)));

        IRenderedComponent<ProjectPage> page = ShowProject();

        ProjectQuery sent = ProjectLoads()[^1];
        Assert.Equal(TaskSort.Position, sent.Sort);
        Assert.DoesNotContain("view=board", Navigation.Uri);
        OpenViewMenu(page);
        Assert.Single(page.FindAll("#save-default"));
        Assert.Single(page.FindAll("#reset-default"));
    }

    [Theory]
    [InlineData("view=board")]
    [InlineData("sort=DueDate")]
    public void A_link_holding_a_view_or_a_sort_shows_that_and_none_of_the_default(string query)
    {
        UseLanguage("en");
        Serve(new SavedViewSettings { Layout = ViewLayout.Board, Where = LATE, Sort = TaskSort.Position, IsDoneGrouped = true });
        Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?{query}");

        ShowProject();

        ProjectQuery sent = ProjectLoads()[^1];
        Assert.Null(sent.Where);
        Assert.Equal(query.Contains("sort") ? TaskSort.DueDate : TaskSort.Position, sent.Sort);
        Assert.DoesNotContain("filter=", Navigation.Uri);
        Assert.Contains(query, Navigation.Uri);
    }

    [Fact]
    public void A_plain_address_applies_the_whole_default_and_a_page_that_matches_it_offers_no_reset()
    {
        UseLanguage("en");
        Serve(new SavedViewSettings { Layout = ViewLayout.Board, Where = LATE, Sort = TaskSort.DueDate });

        IRenderedComponent<ProjectPage> page = ShowProject();

        Assert.Contains("view=board", Navigation.Uri);
        Assert.Contains("sort=DueDate", Navigation.Uri);
        Assert.Contains("filter=", Navigation.Uri);
        OpenViewMenu(page);
        Assert.Empty(page.FindAll("#reset-default"));
    }

    [Fact]
    public void Picking_what_the_project_shows_anyway_is_no_difference_from_its_default()
    {
        UseLanguage("en");
        Serve(new SavedViewSettings());
        IRenderedComponent<ProjectPage> page = ShowProject();
        page.Find("#display-button").Click();

        page.Find("#task-filter-Incomplete").Change("on");
        OpenViewMenu(page);
        Assert.Single(page.FindAll("#reset-default"));
        page.Find("#display-button").Click();
        page.Find("#task-filter-All").Change("on");

        Assert.Empty(page.FindAll("#reset-default"));
    }

    [Fact]
    public void Picking_a_project_sort_names_it_in_the_address_so_a_link_keeps_it()
    {
        UseLanguage("en");
        Serve(new SavedViewSettings { Sort = TaskSort.DueDate });
        Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?sort=-DueDate");
        IRenderedComponent<ProjectPage> page = ShowProject();
        page.Find("#display-button").Click();

        page.Find("#task-sort-Position").Click();

        Assert.Contains("sort=Position", Navigation.Uri);
        Assert.Equal(TaskSort.Position, ProjectLoads()[^1].Sort);
    }

    [Theory]
    [InlineData("en", "Save as default for everyone", "Reset to default")]
    [InlineData("ar", "حفظ كافتراضي للجميع", "العودة إلى الافتراضي")]
    public void Someone_who_may_save_sees_both_buttons_once_the_page_differs_and_saving_sends_what_the_page_holds(string code, string save, string reset)
    {
        UseLanguage(code);
        Serve(new SavedViewSettings());
        Navigation.NavigateTo(ProjectLink.BoardPathOf(PROJECT));
        IRenderedComponent<ProjectPage> page = ShowProject();

        OpenViewMenu(page);
        Assert.Equal(save, page.Find("#save-default").TextContent.Trim());
        Assert.Equal(reset, page.Find("#reset-default").TextContent.Trim());
        page.Find("#save-default").Click();

        SaveDefaultForm form = Assert.Single(Server.Sent<ISavedViewService, SaveDefaultForm>(service => service.SaveDefaultAsync(default!, default)));
        Assert.Equal(PROJECT, form.Target.ProjectId);
        Assert.Equal(SavedViewPage.Project, form.Target.Page);
        Assert.Equal(ViewLayout.Board, form.Settings.Layout);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Views, with unsaved changes", "Views")]
    [InlineData("ar", "العروض، بتغييرات غير محفوظة", "العروض")]
    public void The_Views_button_is_marked_once_the_page_differs_from_its_default_by_more_than_its_tab(string code, string marked, string plain)
    {
        UseLanguage(code);
        Serve(new SavedViewSettings());
        Navigation.NavigateTo(ProjectLink.BoardPathOf(PROJECT));
        IRenderedComponent<ProjectPage> page = ShowProject();
        Assert.Equal(plain, page.Find("#view-menu-toggle").GetAttribute("aria-label"));
        Assert.DoesNotContain("has-changes", page.Find("#view-menu-toggle").ClassList);

        page.Find("#display-button").Click();
        page.Find("#task-sort-DueDate").Click();

        Assert.Equal(marked, page.Find("#view-menu-toggle").GetAttribute("aria-label"));
        Assert.Contains("has-changes", page.Find("#view-menu-toggle").ClassList);
    }

    [Fact]
    public void Someone_who_may_not_save_still_gets_reset()
    {
        UseLanguage("en");
        Serve(new SavedViewSettings(), canSave: false);
        Navigation.NavigateTo(ProjectLink.BoardPathOf(PROJECT));

        IRenderedComponent<ProjectPage> page = ShowProject();
        OpenViewMenu(page);

        Assert.Empty(page.FindAll("#save-default"));
        Assert.Single(page.FindAll("#reset-default"));
    }

    [Fact]
    public void Reset_puts_the_page_back_on_its_default()
    {
        UseLanguage("en");
        Serve(new SavedViewSettings { Where = LATE });
        Navigation.NavigateTo(ProjectLink.BoardPathOf(PROJECT).WithFilter(FilterAddress.Write(ReadyFilters.Of(ReadyFilter.WaitingOnMe))));
        IRenderedComponent<ProjectPage> page = ShowProject();

        OpenViewMenu(page);
        page.Find("#reset-default").Click();

        Assert.DoesNotContain("view=board", Navigation.Uri);
        Assert.Equal(FilterAddress.Write(LATE), System.Web.HttpUtility.ParseQueryString(new Uri(Navigation.Uri).Query)[FilterAddress.QUERY]);
        Assert.Equal(FilterAddress.Write(LATE), FilterAddress.Write(ProjectLoads()[^1].Where));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_Intake_takes_a_filter_and_a_sort_and_opens_on_its_default(string code)
    {
        UseLanguage(code);
        Serve(new SavedViewSettings { Where = LATE, Sort = TaskSort.DueDate });

        IRenderedComponent<IntakePage> page = Render<IntakePage>(parameters => parameters.Add(intake => intake.TeamId, TEAM));

        IntakeQuery sent = Assert.Single(Server.Sent<IIntakeService, IntakeQuery>(service => service.GetIntakeAsync(default!, default)));
        Assert.NotNull(sent.Where);
        Assert.Equal(TaskSort.DueDate, sent.Sort);
        Assert.Single(page.FindAll("#filter-button"));
        Assert.Contains("filter=", Navigation.Uri);
    }

    [Fact]
    public void An_Intake_keeps_its_default_across_its_links()
    {
        UseLanguage("en");
        Serve(new SavedViewSettings { Where = LATE, Sort = TaskSort.DueDate });
        IRenderedComponent<IntakePage> page = Render<IntakePage>(parameters => parameters.Add(intake => intake.TeamId, TEAM));
        string link = page.Find("#intake-task-21 a").GetAttribute("href")!;
        Assert.Contains("filter=", link);
        Assert.Contains("sort=DueDate", link);

        Navigation.NavigateTo(link);

        IntakeQuery sent = Server.Sent<IIntakeService, IntakeQuery>(service => service.GetIntakeAsync(default!, default)).Last();
        Assert.NotNull(sent.Where);
        Assert.Equal(TaskSort.DueDate, sent.Sort);
        OpenViewMenu(page);
        Assert.Empty(page.FindAll("#reset-default"));
    }

    [Fact]
    public void Picking_an_Intake_sort_asks_again_and_offers_saving_it()
    {
        UseLanguage("en");
        Serve(new SavedViewSettings());
        IRenderedComponent<IntakePage> page = Render<IntakePage>(parameters => parameters.Add(intake => intake.TeamId, TEAM));
        page.Find("#sort-menu").Click();
        Assert.Single(page.FindAll("#task-sort-Name"));
        Assert.Empty(page.FindAll("#task-sort-Assignee"));

        page.Find("#task-sort-DueDate").Click();

        Assert.Equal(TaskSort.DueDate, Server.Sent<IIntakeService, IntakeQuery>(service => service.GetIntakeAsync(default!, default)).Last().Sort);
        OpenViewMenu(page);
        page.Find("#save-default").Click();
        SaveDefaultForm form = Assert.Single(Server.Sent<ISavedViewService, SaveDefaultForm>(service => service.SaveDefaultAsync(default!, default)));
        Assert.Equal(SavedViewPage.Intake, form.Target.Page);
        Assert.Equal(TEAM, form.Target.TeamId);
        Assert.Equal(TaskSort.DueDate, form.Settings.Sort);
    }

    [Fact]
    public void An_Intake_shows_the_newest_first_by_created_date_reversed()
    {
        UseLanguage("en");
        Serve(new SavedViewSettings());
        IRenderedComponent<IntakePage> page = Render<IntakePage>(parameters => parameters.Add(intake => intake.TeamId, TEAM));

        page.Find("#sort-menu").Click();
        page.Find("#task-sort-CreatedAt").Click();
        page.Find("#sort-menu").Click();
        page.Find("#sort-descending").Click();

        IntakeQuery sent = Server.Sent<IIntakeService, IntakeQuery>(service => service.GetIntakeAsync(default!, default)).Last();
        Assert.Equal((TaskSort.CreatedAt, true), (sent.Sort, sent.IsSortDescending));
    }

    [Fact]
    public void My_Tasks_opens_on_the_callers_default_filter_unless_the_link_names_one()
    {
        UseLanguage("en");
        Serve(new SavedViewSettings { Where = LATE });

        ShowMyTasks();

        Assert.NotNull(Assert.Single(Server.Sent<IMyWorkService, MyTasksQuery>(service => service.GetMyTasksAsync(default!, default))).Where);
        Assert.Contains("filter=", Navigation.Uri);
    }

    [Fact]
    public void My_Tasks_saves_the_filter_it_shows()
    {
        UseLanguage("en");
        Serve(new SavedViewSettings());
        Navigation.NavigateTo(MyTasksPage.ROUTE.WithFilter(FilterAddress.Write(LATE)));
        IRenderedComponent<MyTasksPage> page = ShowMyTasks();

        OpenViewMenu(page);
        page.Find("#save-default").Click();

        SaveDefaultForm form = Assert.Single(Server.Sent<ISavedViewService, SaveDefaultForm>(service => service.SaveDefaultAsync(default!, default)));
        Assert.Equal(SavedViewPage.MyTasks, form.Target.Page);
        Assert.Equal(FilterAddress.Write(LATE), FilterAddress.Write(form.Settings.Where));
    }

    [Fact]
    public void The_Inbox_opens_on_the_default_queue()
    {
        UseLanguage("en");
        Serve(new SavedViewSettings { Queue = InboxQueue.ReviewsForMe });

        Render<InboxPage>();

        Assert.Equal([InboxQueue.ReviewsForMe], Server.Sent<IInboxService, InboxQueue>(service => service.GetItemsAsync(default, default)));
    }

    [Fact]
    public void A_link_to_a_queue_wins_over_the_Inbox_default()
    {
        UseLanguage("en");
        Serve(new SavedViewSettings { Queue = InboxQueue.ReviewsForMe });
        Navigation.NavigateTo(InboxLink.PathOf(InboxView.Activity));

        Render<InboxPage>();

        Assert.Equal([InboxQueue.Activity], Server.Sent<IInboxService, InboxQueue>(service => service.GetItemsAsync(default, default)));
    }

    [Fact]
    public void The_Inbox_resets_to_the_default_queue_and_saves_the_one_it_shows()
    {
        UseLanguage("en");
        Serve(new SavedViewSettings { Queue = InboxQueue.ReviewsForMe });
        Navigation.NavigateTo(InboxLink.PathOf(InboxView.Activity));
        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        page.Find("#reset-default").Click();
        Assert.Contains("view=reviewsforme", Navigation.Uri);

        Navigation.NavigateTo(InboxLink.PathOf(InboxView.Activity));
        page.Find("#save-default").Click();
        SaveDefaultForm form = Assert.Single(Server.Sent<ISavedViewService, SaveDefaultForm>(service => service.SaveDefaultAsync(default!, default)));
        Assert.Equal(SavedViewPage.Inbox, form.Target.Page);
        Assert.Equal(InboxQueue.Activity, form.Settings.Queue);
        Assert.Empty(page.FindAll("#save-default, #reset-default"));
    }

    [Theory]
    [InlineData("en", "No longer available")]
    [InlineData("ar", "لم يعد متاحاً")]
    public void The_chip_shows_a_condition_naming_something_gone_as_unavailable(string code, string unavailable)
    {
        UseLanguage(code);
        FilterGroup gone = new() { Conditions = [new FilterCondition { Field = FilterField.Tag, Operator = FilterOperator.Is, Values = ["99"] }] };
        Serve(new SavedViewSettings { Where = gone });
        Server.Answer<ITaskFilterService, FilterGroup?, FilterGroup?>(service => service.MarkUnavailableAsync(default, default, default), filter =>
        {
            filter!.Conditions.ForEach(condition => condition.IsUnavailable = true);
            return filter;
        });

        IRenderedComponent<MyTasksPage> page = ShowMyTasks();
        Assert.Contains("is-unavailable", page.Find("#filter-chips .filter-chip").ClassList);
        page.Find("#filter-chip-0-button").Click();

        Assert.Equal(unavailable, page.Find("#filter-chip-0-unavailable").TextContent.Trim());
    }

    [Fact]
    public void A_filter_that_reaches_a_closed_builder_leaves_it_closed_and_marks_its_button()
    {
        UseLanguage("en");
        IRenderedComponent<FilterBuilder> builder = Render<FilterBuilder>();
        Assert.Equal("false", builder.Find("#filter-button").GetAttribute("aria-expanded"));

        builder.Render(parameters => parameters.Add(filter => filter.Text, FilterAddress.Write(LATE)));

        Assert.Equal("false", builder.Find("#filter-button").GetAttribute("aria-expanded"));
        Assert.Contains("filter-on", builder.Find("#filter-button").ClassName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_default_read_for_a_project_left_before_it_answers_is_dropped()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowProject();
        TaskCompletionSource<PageDefault> left = Server.HoldNext<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
        Task leaving = page.InvokeAsync(() => page.Render(parameters => parameters.Add(project => project.ProjectId, PROJECT + 1)));
        page.Render(parameters => parameters.Add(project => project.ProjectId, PROJECT));
        Assert.DoesNotContain("view=board", Navigation.Uri);

        int rendersBeforeLateRead = page.RenderCount;
        left.SetResult(new PageDefault(new SavedViewSummary(1, "Default", true, new SavedViewSettings { Layout = ViewLayout.Board, Sort = TaskSort.DueDate }), true));
        await leaving;
        page.WaitForState(() => page.RenderCount > rendersBeforeLateRead);

        Assert.DoesNotContain("view=board", Navigation.Uri);
        Assert.Equal(TaskSort.Position, ProjectLoads()[^1].Sort);
    }

    [Fact]
    public async Task Returning_to_a_project_before_the_left_ones_default_answers_opens_on_its_own_default()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowProject();
        Serve(new SavedViewSettings { Layout = ViewLayout.Board, Sort = TaskSort.DueDate });
        TaskCompletionSource<PageDefault> left = Server.HoldNext<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
        Task leaving = page.InvokeAsync(() => page.Render(parameters => parameters.Add(project => project.ProjectId, PROJECT + 1)));

        page.Render(parameters => parameters.Add(project => project.ProjectId, PROJECT));
        int rendersBeforeLateRead = page.RenderCount;
        left.SetResult(new PageDefault(null, true));
        await leaving;
        page.WaitForState(() => page.RenderCount > rendersBeforeLateRead);

        Assert.Contains("view=board", Navigation.Uri);
        Assert.Equal(TaskSort.DueDate, ProjectLoads()[^1].Sort);
    }

    [Fact]
    public async Task A_default_saved_on_a_project_left_before_it_is_read_again_stays_off_the_next_project()
    {
        UseLanguage("en");
        Serve(new SavedViewSettings());
        Server.Answer<IProjectService, ProjectQuery, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            query => DefaultServerAnswers.LAUNCH_DETAIL with { Id = query.ProjectId });
        Navigation.NavigateTo(ProjectLink.BoardPathOf(PROJECT));
        IRenderedComponent<ProjectPage> page = ShowProject();
        OpenViewMenu(page);
        TaskCompletionSource<PageDefault> left = Server.HoldNext<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
        Task saving = page.Find("#save-default").ClickAsync(new MouseEventArgs());

        Navigation.NavigateTo(ProjectLink.BoardPathOf(PROJECT + 1));
        page.Render(parameters => parameters.Add(project => project.ProjectId, PROJECT + 1));
        left.SetResult(new PageDefault(new SavedViewSummary(1, "Default", true, new SavedViewSettings { Layout = ViewLayout.Board, Sort = TaskSort.DueDate }), true));
        await saving;
        OpenViewMenu(page);
        await page.WaitForElement("#reset-default").ClickAsync();

        Assert.DoesNotContain("view=board", Navigation.Uri);
        Assert.Contains(ProjectLink.PathOf(PROJECT + 1), Navigation.Uri);
        Assert.Equal(TaskSort.Position, ProjectLoads()[^1].Sort);
    }

    private void Serve(SavedViewSettings settings, bool canSave = true) => Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default),
        new PageDefault(new SavedViewSummary(1, "Default", true, settings), canSave));

    private IRenderedComponent<ProjectPage> ShowProject() => Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, PROJECT));

    private IRenderedComponent<MyTasksPage> ShowMyTasks() => Render<CascadingValue<SignedInPerson>>(parameters => parameters
        .Add(value => value.Value, new SignedInPerson(1, "Huda", false, HasLetterShortcuts: true))
        .AddChildContent<MyTasksPage>()).FindComponent<MyTasksPage>();
}
