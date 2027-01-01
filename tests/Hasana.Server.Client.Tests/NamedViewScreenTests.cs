using Bunit;
using Hasana.Application.Calendar;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Views;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;
using Hasana.Server.Client.Browser;
using PageViews = Hasana.Application.Views.PageViews;
using ViewMenu = Hasana.Server.Client.Components.ViewMenu;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class NamedViewScreenTests : LocalisedContextBase
{
    private const long PROJECT = DefaultServerAnswers.LAUNCH;
    private const long TEAM = 1;
    private const long BOARD = 7;
    private const long PLAIN = 8;
    private const long BY_DUE_DATE = 9;
    private const long MADE = 50;

    private static readonly FilterGroup LATE = ReadyFilters.Of(ReadyFilter.Late);
    private static readonly SavedViewSummary PLAIN_VIEW = new(PLAIN, "Plain", false, new SavedViewSettings());
    private static readonly SavedViewSummary MADE_VIEW = new(MADE, "Mine", false, new SavedViewSettings { Layout = ViewLayout.Board });

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public NamedViewScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), new FilterChoices([], [], [], [], [], [], [], null));
        Server.Answer<ISavedViewService, PageViews>(service => service.GetViewsAsync(default!, default), new PageViews(
            [new ViewListing(PLAIN, "Plain", false), new ViewListing(BOARD, "Late board", true)], true));
        Server.Answer<ISavedViewService, ViewReference, FoundView>(service => service.GetViewAsync(default!, default), reference => new FoundView(reference.ViewId switch
        {
            BOARD => new SavedViewSummary(BOARD, "Late board", true, new SavedViewSettings { Layout = ViewLayout.Board, Where = LATE, Sort = TaskSort.DueDate, IsDoneGrouped = true }.ForPage(reference.Target.Page)),
            PLAIN => PLAIN_VIEW,
            BY_DUE_DATE => new SavedViewSummary(BY_DUE_DATE, "By Due date", false, new SavedViewSettings { Sort = TaskSort.DueDate }),
            MADE => MADE_VIEW,
            _ => null,
        }));
    }

    [Theory]
    [InlineData("en", "Views", "Default")]
    [InlineData("ar", "العروض", "الافتراضي")]
    public void The_menu_lists_the_views_it_is_given_in_order_each_time_it_opens(string code, string views, string defaultBadge)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowProject();
        Assert.Equal(views, page.Find("#view-menu-toggle").TextContent.Trim());

        page.Find("#view-menu-toggle").Click();
        page.Find("#view-menu-toggle").Click();
        page.Find("#view-menu-toggle").Click();

        Assert.Equal(2, Server.Sent<ISavedViewService, SavedViewTarget>(service => service.GetViewsAsync(default!, default)).Count);
        Assert.Equal(["Plain", $"Late board{defaultBadge}"], page.FindAll("#view-menu-list a").Select(item => item.TextContent.Trim()).ToArray());
        Assert.Contains($"named={PLAIN}", page.Find($"#view-item-{PLAIN}").GetAttribute("href"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_view_link_shows_the_views_latest_layout_filter_sort_and_grouping_and_matches_it()
    {
        UseLanguage("en");
        Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?named={BOARD}");

        IRenderedComponent<ProjectPage> page = ShowProject();

        ProjectQuery sent = ProjectLoads()[^1];
        Assert.Equal(FilterAddress.Write(LATE), FilterAddress.Write(sent.Where));
        Assert.Equal(TaskSort.DueDate, sent.Sort);
        Assert.Contains("view=board", Navigation.Uri);
        Assert.Contains($"named={BOARD}", Navigation.Uri);
        Assert.Equal("Late board", page.Find("#view-menu-toggle").TextContent.Trim());
        Assert.Equal("Late board", page.Find("#view-menu-toggle bdi").TextContent);
        Assert.DoesNotContain("has-changes", page.Find("#view-menu-toggle").ClassList);
        OpenViewMenu(page);
        Assert.Empty(page.FindAll("#reset-view"));
        Assert.Empty(page.FindAll("#save-view"));
    }

    [Fact]
    public void A_link_that_holds_a_filter_wins_over_the_view_and_offers_reset()
    {
        UseLanguage("en");
        Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?named={BOARD}&filter={Uri.EscapeDataString(FilterAddress.Write(ReadyFilters.Of(ReadyFilter.WaitingOnMe))!)}");

        IRenderedComponent<ProjectPage> page = ShowProject();

        Assert.DoesNotContain("view=board", Navigation.Uri);
        OpenViewMenu(page);
        Assert.Single(page.FindAll("#reset-view"));
        Assert.Single(page.FindAll("#save-view"));
        Assert.Empty(page.FindAll("#reset-default"));
        page.Find("#reset-view").Click();
        Assert.Equal(FilterAddress.Write(LATE), FilterAddress.Write(ProjectLoads()[^1].Where));
        Assert.Contains("view=board", Navigation.Uri);
        OpenViewMenu(page);
        Assert.Empty(page.FindAll("#reset-view"));
    }

    [Fact]
    public void Another_layout_tab_keeps_the_views_filter_and_sort_and_shows_the_page_as_differing()
    {
        UseLanguage("en");
        Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?named={BOARD}");
        IRenderedComponent<ProjectPage> page = ShowProject();
        string list = page.Find("#view-list").GetAttribute("href")!;
        Assert.Contains($"named={BOARD}", list);

        Navigation.NavigateTo(list);

        ProjectQuery sent = ProjectLoads()[^1];
        Assert.Equal(FilterAddress.Write(LATE), FilterAddress.Write(sent.Where));
        Assert.Equal(TaskSort.DueDate, sent.Sort);
        Assert.DoesNotContain("view=board", Navigation.Uri);
        Assert.Contains("has-changes", page.Find("#view-menu-toggle").ClassList);
        OpenViewMenu(page);
        Assert.Single(page.FindAll("#reset-view"));
    }

    [Theory]
    [InlineData("en", "That view was deleted, so this page opened on its default.")]
    [InlineData("ar", "حُذف ذلك العرض، لذلك فُتحت الصفحة على عرضها الافتراضي.")]
    public void A_link_to_a_deleted_view_opens_the_default_with_a_notice(string code, string notice)
    {
        UseLanguage(code);
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default),
            new PageDefault(new SavedViewSummary(BOARD, "Late board", true, new SavedViewSettings { Layout = ViewLayout.Board, Sort = TaskSort.DueDate }), true));
        Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?named=999");

        IRenderedComponent<ProjectPage> page = ShowProject();

        Assert.Equal(notice, page.Find("#view-gone").TextContent.Trim());
        Assert.Contains("view=board", Navigation.Uri);
        Assert.DoesNotContain("named=", Navigation.Uri);
        Assert.Equal(TaskSort.DueDate, ProjectLoads()[^1].Sort);
    }

    [Fact]
    public void Someone_who_may_save_makes_a_view_of_what_the_page_holds_and_lands_on_it()
    {
        UseLanguage("en");
        Navigation.NavigateTo(ProjectLink.BoardPathOf(PROJECT));
        IRenderedComponent<ProjectPage> page = ShowProject();

        OpenViewMenu(page);
        page.EnterName("new-view-name", "Mine");

        NewViewForm form = Assert.Single(Server.Sent<ISavedViewService, NewViewForm>(service => service.CreateViewAsync(default!, default)));
        Assert.Equal(("Mine", ViewLayout.Board, PROJECT), (form.Name, form.Settings.Layout, form.Target.ProjectId));
        Assert.Contains($"named={MADE}", Navigation.Uri);
    }

    [Fact]
    public void A_new_view_saved_while_the_shown_one_is_read_again_is_the_only_one_active()
    {
        UseLanguage("en");
        Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?named={PLAIN}");
        IRenderedComponent<ProjectPage> page = ShowProject();
        Server.ClearCalls();
        TaskCompletionSource<FoundView> first = Server.HoldNext<ISavedViewService, FoundView>(service => service.GetViewAsync(default!, default));
        TaskCompletionSource<FoundView> second = Server.HoldNext<ISavedViewService, FoundView>(service => service.GetViewAsync(default!, default));

        OpenViewMenu(page);
        page.EnterName("new-view-name", "Mine");
        page.WaitForAssertion(() => Assert.Equal(2, ViewsRead().Count));
        (TaskCompletionSource<FoundView> made, TaskCompletionSource<FoundView> plain) = ViewsRead()[0].ViewId == MADE ? (first, second) : (second, first);
        made.SetResult(new FoundView(MADE_VIEW));
        page.WaitForAssertion(() => Assert.Equal("Mine", page.Find("#view-menu-toggle").TextContent.Trim()));
        int rendersBeforeLateRead = page.RenderCount;
        plain.SetResult(new FoundView(PLAIN_VIEW));
        page.WaitForState(() => page.RenderCount > rendersBeforeLateRead);

        Assert.Equal("Mine", page.Find("#view-menu-toggle").TextContent.Trim());
        Server.Answer<ISavedViewService, PageViews>(service => service.GetViewsAsync(default!, default), new PageViews(
            [new ViewListing(MADE, "Mine", false), new ViewListing(PLAIN, "Plain", false), new ViewListing(BOARD, "Late board", true)], true));
        page.Find("#view-menu-toggle").Click();
        Assert.Equal("true", page.Find($"#view-item-{MADE}").GetAttribute("aria-current"));
        Assert.Contains($"named={MADE}", Navigation.Uri);
    }

    [Fact]
    public async Task A_view_read_for_a_link_left_before_it_answers_is_dropped()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowProject();
        TaskCompletionSource<FoundView> left = Server.HoldNext<ISavedViewService, FoundView>(service => service.GetViewAsync(default!, default));
        Task leaving = page.InvokeAsync(() => Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?named={BOARD}"));

        Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?named={PLAIN}");
        page.WaitForAssertion(() => Assert.Equal("Plain", page.Find("#view-menu-toggle").TextContent.Trim()));
        left.SetResult(new FoundView(new SavedViewSummary(BOARD, "Late board", true, new SavedViewSettings { Layout = ViewLayout.Board, Where = LATE, Sort = TaskSort.DueDate })));
        await leaving;
        await page.InvokeAsync(Task.Yield);

        Assert.Equal("Plain", page.Find("#view-menu-toggle").TextContent.Trim());
        Assert.Contains($"named={PLAIN}", Navigation.Uri);
        Assert.DoesNotContain("view=board", Navigation.Uri);
        Assert.Null(ProjectLoads()[^1].Where);
    }

    [Fact]
    public void A_refused_new_view_is_taken_back_and_the_menu_says_why_with_its_name_kept()
    {
        UseLanguage("en");
        Server.Answer<ISavedViewService, long>(service => service.CreateViewAsync(default!, default), () => throw new RefusedException(Refusal.ViewNameTaken));
        IRenderedComponent<ProjectPage> page = ShowProject();

        OpenViewMenu(page);
        page.EnterName("new-view-name", "plain");

        Assert.Contains("Another view of this page has that name.", page.Find("[role=alert]").TextContent);
        Assert.Equal("Views", page.Find("#view-menu-toggle").TextContent.Trim());
        Assert.Equal("plain", page.Find("#new-view-name").GetAttribute("value"));
    }

    [Fact]
    public void The_shown_view_is_renamed_made_default_changed_and_deleted_by_whoever_may_save()
    {
        UseLanguage("en");
        Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?named={PLAIN}");
        IRenderedComponent<ProjectPage> page = ShowProject();

        OpenViewMenu(page);
        page.Find("#rename-view-button").Click();
        page.EnterName("rename-view-name", "Plainer");
        OpenViewMenu(page);
        page.Find("#make-default-view").Click();
        OpenViewMenu(page);
        page.Find("#delete-view-confirm").Click();

        RenameViewForm rename = Assert.Single(Server.Sent<ISavedViewService, RenameViewForm>(service => service.RenameViewAsync(default!, default)));
        Assert.Equal((PLAIN, "Plainer"), (rename.ViewId, rename.Name));
        Assert.Equal(PLAIN, Assert.Single(Server.Sent<ISavedViewService, ViewReference>(service => service.SetDefaultViewAsync(default!, default))).ViewId);
        Assert.Equal(PLAIN, Assert.Single(Server.Sent<ISavedViewService, ViewReference>(service => service.DeleteViewAsync(default!, default))).ViewId);
        Assert.DoesNotContain("named=", Navigation.Uri);
    }

    [Theory]
    [InlineData("en", "Update “Mine”", "Save as default for everyone", "Views")]
    [InlineData("ar", "تحديث «Mine»", "حفظ كافتراضي للجميع", "العروض")]
    public void A_default_that_a_person_named_is_updated_by_its_name_and_names_the_button_while_the_page_holds_it(string code, string update, string save, string views)
    {
        UseLanguage(code);
        AnswerDefault("Mine");
        IRenderedComponent<ProjectPage> page = ShowProject();
        Assert.Equal("Mine", page.Find("#view-menu-toggle").TextContent.Trim());

        Navigation.NavigateTo($"{ProjectLink.BoardPathOf(PROJECT)}&sort=DueDate");
        Assert.Equal(views, page.Find("#view-menu-toggle").TextContent.Trim());
        OpenViewMenu(page);
        Assert.Equal(update, page.Find("#update-default").TextContent.Trim());
        Assert.Equal(save, page.Find("#save-default").TextContent.Trim());
        AssertFitsAPhone(page);
        page.Find("#update-default").Click();

        ChangeViewForm form = Assert.Single(Server.Sent<ISavedViewService, ChangeViewForm>(service => service.ChangeViewAsync(default!, default)));
        Assert.Equal((MADE, ViewLayout.Board, TaskSort.DueDate), (form.ViewId, form.Settings.Layout, form.Settings.Sort));
        Assert.Empty(Server.CallsTo<ISavedViewService>(service => service.SaveDefaultAsync(default!, default)));
    }

    [Theory]
    [InlineData("Default")]
    [InlineData("Default 2")]
    public void A_default_that_nobody_named_is_saved_over_and_names_nothing(string name)
    {
        UseLanguage("en");
        AnswerDefault(name);
        IRenderedComponent<ProjectPage> page = ShowProject();
        Assert.Equal("Views", page.Find("#view-menu-toggle").TextContent.Trim());

        Navigation.NavigateTo(ProjectLink.BoardPathOf(PROJECT));
        OpenViewMenu(page);

        Assert.Empty(page.FindAll("#update-default"));
        Assert.Single(page.FindAll("#save-default"));
    }

    [Theory]
    [InlineData("en", "Save as new view for everyone", "Make default for everyone", "Save as new view", "Make default")]
    [InlineData("ar", "حفظ كعرض جديد للجميع", "جعله الافتراضي للجميع", "حفظ كعرض جديد", "جعله الافتراضي")]
    public void A_shared_page_says_its_views_are_everyones_and_a_personal_one_does_not(string code, string save, string make, string ownSave, string ownMake)
    {
        UseLanguage(code);
        Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?named={PLAIN}");
        IRenderedComponent<ProjectPage> project = ShowProject();
        OpenViewMenu(project);
        Assert.Equal(save, project.Find("#new-view-name").GetAttribute("aria-label"));
        Assert.Equal(make, project.Find("#make-default-view").TextContent.Trim());

        IRenderedComponent<ViewMenu> own = Render<ViewMenu>(parameters => parameters
            .Add(menu => menu.Target, new SavedViewTarget { Page = SavedViewPage.MyTasks })
            .Add(menu => menu.Default, new PageDefault(null, true))
            .Add(menu => menu.Active, PLAIN_VIEW)
            .Add(menu => menu.Current, new SavedViewSettings()));
        OpenViewMenu(own);

        Assert.Equal(ownSave, own.Find("#new-view-name").GetAttribute("aria-label"));
        Assert.Equal(ownMake, own.Find("#make-default-view").TextContent.Trim());
    }

    [Fact]
    public void Saving_changes_sends_what_the_page_holds_to_the_shown_view()
    {
        UseLanguage("en");
        Navigation.NavigateTo($"{ProjectLink.BoardPathOf(PROJECT)}&named={PLAIN}");
        IRenderedComponent<ProjectPage> page = ShowProject();

        OpenViewMenu(page);
        page.Find("#save-view").Click();

        ChangeViewForm form = Assert.Single(Server.Sent<ISavedViewService, ChangeViewForm>(service => service.ChangeViewAsync(default!, default)));
        Assert.Equal((PLAIN, ViewLayout.Board), (form.ViewId, form.Settings.Layout));
    }

    [Fact]
    public void Someone_who_may_not_save_can_pick_a_view_but_not_manage_them()
    {
        UseLanguage("en");
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default), new PageDefault(null, false));
        Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?named={PLAIN}");

        IRenderedComponent<ProjectPage> page = ShowProject();
        OpenViewMenu(page);

        Assert.Equal(2, page.FindAll("#view-menu-list > *").Count);
        Assert.Empty(page.FindAll("#new-view-name, #rename-view-button, #make-default-view, #delete-view"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_Intake_has_the_same_menu_and_opens_on_a_view(string code)
    {
        UseLanguage(code);
        Navigation.NavigateTo($"/teams/{TEAM}/intake?named={BOARD}");

        IRenderedComponent<IntakePage> page = Render<IntakePage>(parameters => parameters.Add(intake => intake.TeamId, TEAM));

        IntakeQuery sent = Server.Sent<IIntakeService, IntakeQuery>(service => service.GetIntakeAsync(default!, default)).Last();
        Assert.Equal((TaskSort.DueDate, FilterAddress.Write(LATE)), (sent.Sort, FilterAddress.Write(sent.Where)));
        Assert.Single(page.FindAll("#view-menu-toggle"));
        Assert.Contains($"named={BOARD}", Navigation.Uri);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Picking_a_view_on_an_open_Intake_asks_for_its_tasks_once_by_the_views_filter_and_sort()
    {
        UseLanguage("en");
        IRenderedComponent<IntakePage> page = Render<IntakePage>(parameters => parameters.Add(intake => intake.TeamId, TEAM));
        OpenViewMenu(page);
        string link = page.Find($"#view-item-{BOARD}").GetAttribute("href")!;
        Server.ClearCalls();

        Navigation.NavigateTo(link);

        IntakeQuery sent = Assert.Single(IntakeLoads());
        Assert.Equal((TaskSort.DueDate, FilterAddress.Write(LATE)), (sent.Sort, FilterAddress.Write(sent.Where)));
        Assert.Equal("Late board", page.Find("#view-menu-toggle").TextContent.Trim());
    }

    [Fact]
    public void Picking_a_view_that_changes_only_the_sort_of_an_open_Intake_asks_for_its_tasks_again()
    {
        UseLanguage("en");
        Render<IntakePage>(parameters => parameters.Add(intake => intake.TeamId, TEAM));
        Server.ClearCalls();

        Navigation.NavigateTo($"{IntakeLink.PathOf(TEAM)}?named={BY_DUE_DATE}");

        IntakeQuery sent = Assert.Single(IntakeLoads());
        Assert.Equal(TaskSort.DueDate, sent.Sort);
        Assert.Null(sent.Where);
    }

    [Theory]
    [InlineData("en", "Views", "Default")]
    [InlineData("ar", "العروض", "الافتراضي")]
    public void My_Tasks_picks_a_view_without_putting_a_link_to_it_in_the_address(string code, string views, string defaultBadge)
    {
        UseLanguage(code);
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), MyTaskLists.Of(new MyTaskRow(new TaskRow(11, "Rig the cape", WorkStatus.ToDo, 0), null, true)));
        IRenderedComponent<MyTasksPage> page = Render<MyTasksPage>();
        Assert.Equal(views, page.Find("#view-menu-toggle").TextContent.Trim());

        page.Find("#view-menu-toggle").Click();
        Assert.Empty(page.FindAll("#view-menu-list a"));
        Assert.Equal(["Plain", $"Late board{defaultBadge}"], page.FindAll("#view-menu-list button").Select(item => item.TextContent.Trim()).ToArray());
        page.Find($"#view-item-{BOARD}").Click();

        Assert.Equal(FilterAddress.Write(LATE), FilterAddress.Write(LastMyTasks().Where));
        Assert.Contains("view=board", Navigation.Uri);
        Assert.DoesNotContain("named=", Navigation.Uri);
        Assert.Equal("Late board", page.Find("#view-menu-toggle bdi").TextContent);
        Assert.Single(page.FindAll("#my-board"));
        OpenViewMenu(page);
        Assert.Empty(page.FindAll("#reset-view"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void My_Tasks_ignores_a_view_named_in_the_address()
    {
        UseLanguage("en");
        Navigation.NavigateTo($"{MyTasksPage.ROUTE}?named={BOARD}");

        IRenderedComponent<MyTasksPage> page = Render<MyTasksPage>();

        Assert.Empty(Server.Sent<ISavedViewService, ViewReference>(service => service.GetViewAsync(default!, default)));
        Assert.Equal("Views", page.Find("#view-menu-toggle").TextContent.Trim());
    }

    [Fact]
    public void My_Tasks_opens_on_the_layout_of_its_default()
    {
        UseLanguage("en");
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default),
            new PageDefault(new SavedViewSummary(BOARD, "Late board", true, new SavedViewSettings { Layout = ViewLayout.Board }), true));

        IRenderedComponent<MyTasksPage> page = Render<MyTasksPage>();

        Assert.Contains("view=board", Navigation.Uri);
        Assert.Single(page.FindAll("#my-board"));
        OpenViewMenu(page);
        Assert.Empty(page.FindAll("#reset-default"));
    }

    [Fact]
    public void Another_My_Tasks_tab_keeps_the_views_filter_and_offers_reset_and_saving()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = Render<MyTasksPage>();
        PickView(page, BOARD);

        Navigation.NavigateTo(page.Find("#view-list").GetAttribute("href")!);

        Assert.Equal(FilterAddress.Write(LATE), FilterAddress.Write(LastMyTasks().Where));
        Assert.DoesNotContain("view=board", Navigation.Uri);
        OpenViewMenu(page);
        page.Find("#save-view").Click();
        ChangeViewForm form = Assert.Single(Server.Sent<ISavedViewService, ChangeViewForm>(service => service.ChangeViewAsync(default!, default)));
        Assert.Equal((BOARD, ViewLayout.List, SavedViewPage.MyTasks), (form.ViewId, form.Settings.Layout, form.Target.Page));
        OpenViewMenu(page);
        page.Find("#reset-view").Click();
        Assert.Contains("view=board", Navigation.Uri);
    }

    [Fact]
    public void A_new_My_Tasks_view_holds_what_the_page_shows_and_is_the_one_shown()
    {
        UseLanguage("en");
        Navigation.NavigateTo($"{MyTasksPage.ROUTE}?view=board");
        IRenderedComponent<MyTasksPage> page = Render<MyTasksPage>();

        OpenViewMenu(page);
        page.EnterName("new-view-name", "Mine");

        NewViewForm form = Assert.Single(Server.Sent<ISavedViewService, NewViewForm>(service => service.CreateViewAsync(default!, default)));
        Assert.Equal(("Mine", ViewLayout.Board, SavedViewPage.MyTasks), (form.Name, form.Settings.Layout, form.Target.Page));
        Assert.Equal("Mine", page.Find("#view-menu-toggle").TextContent.Trim());
        Assert.DoesNotContain("named=", Navigation.Uri);
    }

    [Theory]
    [InlineData("en", "The view Plainer is deleted. The tasks stay as they are.")]
    [InlineData("ar", "يُحذف العرض Plainer. وتبقى المهام كما هي.")]
    public void The_shown_My_Tasks_view_is_renamed_made_default_and_deleted(string code, string intro)
    {
        UseLanguage(code);
        IRenderedComponent<MyTasksPage> page = Render<MyTasksPage>();
        PickView(page, PLAIN);

        OpenViewMenu(page);
        page.Find("#rename-view-button").Click();
        page.EnterName("rename-view-name", "Plainer");
        OpenViewMenu(page);
        page.Find("#make-default-view").Click();
        OpenViewMenu(page);
        Assert.Contains(intro, page.Find("#view-menu-panel").TextContent);
        page.Find("#delete-view-confirm").Click();

        Assert.Equal("Plainer", Assert.Single(Server.Sent<ISavedViewService, RenameViewForm>(service => service.RenameViewAsync(default!, default))).Name);
        Assert.Equal(PLAIN, Assert.Single(Server.Sent<ISavedViewService, ViewReference>(service => service.SetDefaultViewAsync(default!, default))).ViewId);
        Assert.Equal(PLAIN, Assert.Single(Server.Sent<ISavedViewService, ViewReference>(service => service.DeleteViewAsync(default!, default))).ViewId);
        OpenViewMenu(page);
        Assert.Empty(page.FindAll("#rename-view-button, #delete-view"));
    }

    [Fact]
    public void Picking_a_My_Tasks_view_deleted_elsewhere_opens_the_default_with_a_notice()
    {
        UseLanguage("en");
        Server.Answer<ISavedViewService, PageViews>(service => service.GetViewsAsync(default!, default), new PageViews([new ViewListing(999, "Gone", false)], true));
        Navigation.NavigateTo($"{MyTasksPage.ROUTE}?view=board");
        IRenderedComponent<MyTasksPage> page = Render<MyTasksPage>();

        PickView(page, 999);

        Assert.Single(page.FindAll("#view-gone"));
        Assert.DoesNotContain("view=board", Navigation.Uri);
    }

    [Fact]
    public async Task The_My_Tasks_board_picked_while_the_defaults_rows_load_stays_with_one_more_load()
    {
        UseLanguage("en");
        TaskCompletionSource<PageDefault> reading = Server.HoldNext<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
        Server.HoldNext<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default));
        Server.HoldNext<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default));
        IRenderedComponent<MyTasksPage> page = Render<MyTasksPage>();
        Assert.Single(MyTasksLoads());
        reading.SetResult(new PageDefault(new SavedViewSummary(BOARD, "Late", true, new SavedViewSettings { Where = LATE }), true));
        page.WaitForAssertion(() => Assert.Equal(2, MyTasksLoads().Count));

        await page.InvokeAsync(() => Navigation.NavigateTo(page.Find("#view-board").GetAttribute("href")!));

        page.WaitForAssertion(() => Assert.Single(page.FindAll("#my-board")));
        Assert.EndsWith("?view=board", Navigation.Uri);
        Assert.Equal(3, MyTasksLoads().Count);
        Assert.Null(LastMyTasks().Where);
    }

    [Fact]
    public void My_Tasks_asked_for_beside_a_default_that_filters_shows_only_the_rows_of_that_filter()
    {
        UseLanguage("en");
        TaskCompletionSource<PageDefault> reading = Server.HoldNext<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
        Server.HoldNext<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default)).SetResult(new MyTasks([MyTaskLists.Group(new MyTaskRow(new TaskRow(71, "Not late", WorkStatus.ToDo, 0), null, true))]));
        IRenderedComponent<MyTasksPage> page = Render<MyTasksPage>();
        Assert.Empty(page.FindAll("#my-task-71"));

        reading.SetResult(new PageDefault(new SavedViewSummary(BOARD, "Late", true, new SavedViewSettings { Where = LATE }), true));

        page.WaitForAssertion(() => Assert.NotNull(LastMyTasks().Where));
        Assert.Empty(page.FindAll("#my-task-71"));
    }

    [Fact]
    public void My_Tasks_and_the_Inbox_are_asked_for_before_the_calendar_and_the_default_are_known()
    {
        UseLanguage("en");
        Server.Hold<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default));
        Server.Hold<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));

        Render<MyTasksPage>();
        Render<InboxPage>();

        Assert.Single(MyTasksLoads());
        Assert.NotEmpty(Server.CallsTo<IInboxService>(service => service.GetQueuesAsync(default)));
    }

    [Fact]
    public void The_Inbox_lists_its_items_while_the_Intakes_are_read()
    {
        UseLanguage("en");
        Server.Hold<ITeamService, TeamList>(service => service.GetTeamsAsync(default));

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.NotEmpty(page.FindAll("#inbox-All"));
        Assert.Empty(page.FindAll("#inbox-Intake"));
    }

    [Fact]
    public void My_Tasks_asked_for_beside_a_default_that_changes_nothing_is_asked_for_once()
    {
        UseLanguage("en");
        TaskCompletionSource<PageDefault> reading = Server.HoldNext<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks([MyTaskLists.Group(new MyTaskRow(new TaskRow(71, "Rig", WorkStatus.ToDo, 0), null, true))]));
        IRenderedComponent<MyTasksPage> page = Render<MyTasksPage>();

        reading.SetResult(new PageDefault(null, true));

        page.WaitForAssertion(() => Assert.Single(page.FindAll("#my-task-71")));
        Assert.Single(MyTasksLoads());
    }

    [Fact]
    public void My_Tasks_keeps_the_sort_and_adds_the_quick_filter_to_a_view_and_shows_them_again()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = Render<MyTasksPage>();
        PickView(page, BOARD);
        Assert.Contains("sort=DueDate", Navigation.Uri);
        Assert.Equal("Sort: Due date", page.Find("#sort-menu").TextContent.Trim());

        page.Find("#quick-WaitingOnOthers").Click();
        OpenViewMenu(page);
        page.Find("#save-view").Click();
        ChangeViewForm form = Assert.Single(Server.Sent<ISavedViewService, ChangeViewForm>(service => service.ChangeViewAsync(default!, default)));
        Assert.Equal(TaskSort.DueDate, form.Settings.Sort);
        Assert.Equal([FilterField.Late, .. ReadyFilters.WaitingOnOthers().Conditions.Select(condition => condition.Field)], form.Settings.Where!.Conditions.Select(condition => condition.Field));

        PickView(page, PLAIN);
        Assert.DoesNotContain("sort=", Navigation.Uri);
        Assert.Equal("Sort", page.Find("#sort-menu").TextContent.Trim());
    }

    [Fact]
    public void A_sort_in_the_address_of_My_Tasks_loads_nothing()
    {
        UseLanguage("en");
        Render<MyTasksPage>();

        Navigation.NavigateTo($"{MyTasksPage.ROUTE}?sort=DueDate");

        Assert.Single(MyTasksLoads());
    }

    [Fact]
    public void The_Intake_tab_leaves_a_view_for_the_Intakes_own_order()
    {
        UseLanguage("en");
        Navigation.NavigateTo($"{IntakeLink.PathOf(TEAM)}?named={BY_DUE_DATE}");
        IRenderedComponent<IntakePage> page = Render<IntakePage>(parameters => parameters.Add(intake => intake.TeamId, TEAM));
        Server.ClearCalls();

        Navigation.NavigateTo(page.Find("#team-intake").GetAttribute("href")!);

        Assert.Equal(TaskSort.Position, Assert.Single(IntakeLoads()).Sort);
        Assert.Equal("Views", page.Find("#view-menu-toggle").TextContent.Trim());
    }

    private static void PickView(IRenderedComponent<MyTasksPage> page, long viewId)
    {
        page.Find("#view-menu-toggle").Click();
        page.Find($"#view-item-{viewId}").Click();
    }

    private IReadOnlyList<IntakeQuery> IntakeLoads() => Server.Sent<IIntakeService, IntakeQuery>(service => service.GetIntakeAsync(default!, default));

    private IReadOnlyList<MyTasksQuery> MyTasksLoads() => Server.Sent<IMyWorkService, MyTasksQuery>(service => service.GetMyTasksAsync(default!, default));

    private MyTasksQuery LastMyTasks() => MyTasksLoads()[^1];

    private IReadOnlyList<ViewReference> ViewsRead() => Server.Sent<ISavedViewService, ViewReference>(service => service.GetViewAsync(default!, default));

    private IRenderedComponent<ProjectPage> ShowProject() => Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, PROJECT));

    private void AnswerDefault(string name) => Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default),
        new PageDefault(new SavedViewSummary(MADE, name, true, new SavedViewSettings()), true));
}
