using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Intake;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Views;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class NamedViewScreenTests : LocalisedContextBase
{
    private const long PROJECT = DefaultServerAnswers.LAUNCH;
    private const long TEAM = 1;
    private const long BOARD = 7;
    private const long PLAIN = 8;
    private const long MADE = 50;

    private static readonly FilterGroup LATE = ReadyFilters.Of(ReadyFilter.Late);

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public NamedViewScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), new FilterChoices([], [], [], [], [], []));
        Server.Answer<ISavedViewService, PageViews>(service => service.GetViewsAsync(default!, default), new PageViews(
            [new ViewListing(PLAIN, "Plain", false), new ViewListing(BOARD, "Late board", true)], true));
        Server.Answer<ISavedViewService, ViewReference, FoundView>(service => service.GetViewAsync(default!, default), reference => new FoundView(reference.ViewId switch
        {
            BOARD => new SavedViewSummary(BOARD, "Late board", true, new SavedViewSettings { Layout = ViewLayout.Board, Where = LATE, Sort = TaskSort.DueDate, IsDoneGrouped = true }),
            PLAIN => new SavedViewSummary(PLAIN, "Plain", false, new SavedViewSettings()),
            MADE => new SavedViewSummary(MADE, "Mine", false, new SavedViewSettings { Layout = ViewLayout.Board }),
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

        ProjectQuery sent = Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default)).Last();
        Assert.Equal(FilterAddress.Write(LATE), FilterAddress.Write(sent.Where));
        Assert.Equal(TaskSort.DueDate, sent.Sort);
        Assert.Contains("view=board", Navigation.Uri);
        Assert.Contains($"named={BOARD}", Navigation.Uri);
        Assert.Equal("Late board", page.Find("#view-menu-toggle").TextContent.Trim());
        Assert.Equal("Late board", page.Find("#view-menu-toggle bdi").TextContent);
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
        Assert.Single(page.FindAll("#reset-view"));
        Assert.Single(page.FindAll("#save-view"));
        Assert.Empty(page.FindAll("#reset-default"));
        page.Find("#reset-view").Click();
        Assert.Equal(FilterAddress.Write(LATE), FilterAddress.Write(Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default)).Last().Where));
        Assert.Contains("view=board", Navigation.Uri);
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

        ProjectQuery sent = Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default)).Last();
        Assert.Equal(FilterAddress.Write(LATE), FilterAddress.Write(sent.Where));
        Assert.Equal(TaskSort.DueDate, sent.Sort);
        Assert.DoesNotContain("view=board", Navigation.Uri);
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
        Assert.Equal(TaskSort.DueDate, Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default)).Last().Sort);
    }

    [Fact]
    public void Someone_who_may_save_makes_a_view_of_what_the_page_holds_and_lands_on_it()
    {
        UseLanguage("en");
        Navigation.NavigateTo(ProjectLink.BoardPathOf(PROJECT));
        IRenderedComponent<ProjectPage> page = ShowProject();

        page.Find("#new-view-name").Change("Mine");
        page.Find("#new-view-form").Submit();

        NewViewForm form = Assert.Single(Server.Sent<ISavedViewService, NewViewForm>(service => service.CreateViewAsync(default!, default)));
        Assert.Equal(("Mine", ViewLayout.Board, PROJECT), (form.Name, form.Settings.Layout, form.Target.ProjectId));
        Assert.Contains($"named={MADE}", Navigation.Uri);
    }

    [Fact]
    public void A_taken_name_is_refused_in_the_dialog()
    {
        UseLanguage("en");
        Server.Answer<ISavedViewService, long>(service => service.CreateViewAsync(default!, default), () => throw new RefusedException(Refusal.ViewNameTaken));
        IRenderedComponent<ProjectPage> page = ShowProject();

        page.Find("#new-view-name").Change("plain");
        page.Find("#new-view-form").Submit();

        Assert.Contains("Another view of this page has that name.", page.Find("#new-view-form").TextContent);
    }

    [Fact]
    public void The_shown_view_is_renamed_made_default_changed_and_deleted_by_whoever_may_save()
    {
        UseLanguage("en");
        Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?named={PLAIN}");
        IRenderedComponent<ProjectPage> page = ShowProject();

        page.Find("#view-actions-button").Click();
        page.Find("#rename-view-name").Change("Plainer");
        page.Find("#rename-view-form").Submit();
        page.Find("#view-actions-button").Click();
        page.Find("#make-default-view").Click();
        page.Find("#view-actions-button").Click();
        page.Find("#delete-view-confirm").Click();

        RenameViewForm rename = Assert.Single(Server.Sent<ISavedViewService, RenameViewForm>(service => service.RenameViewAsync(default!, default)));
        Assert.Equal((PLAIN, "Plainer"), (rename.ViewId, rename.Name));
        Assert.Equal(PLAIN, Assert.Single(Server.Sent<ISavedViewService, ViewReference>(service => service.SetDefaultViewAsync(default!, default))).ViewId);
        Assert.Equal(PLAIN, Assert.Single(Server.Sent<ISavedViewService, ViewReference>(service => service.DeleteViewAsync(default!, default))).ViewId);
        Assert.DoesNotContain("named=", Navigation.Uri);
    }

    [Fact]
    public void Saving_changes_sends_what_the_page_holds_to_the_shown_view()
    {
        UseLanguage("en");
        Navigation.NavigateTo($"{ProjectLink.BoardPathOf(PROJECT)}&named={PLAIN}");
        IRenderedComponent<ProjectPage> page = ShowProject();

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

        Assert.Empty(page.FindAll("#new-view-open"));
        Assert.Empty(page.FindAll("#view-actions-button"));
        Assert.Single(page.FindAll("#view-menu-toggle"));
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

    private IRenderedComponent<ProjectPage> ShowProject() => Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, PROJECT));
}
