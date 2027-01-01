using Bunit;
using Hasana.Application.Pins;
using Hasana.Application.Projects;
using Hasana.Application.Reports;
using Hasana.Domain.Pins;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectHeaderScreenTests : ProjectPageContextBase
{
    private static readonly WorkReport EMPTY_REPORT = new(
        new ReportDates(new DateOnly(2026, 11, 11), new DateOnly(2026, 12, 8)),
        new CycleFigures(),
        new CycleFigures(),
        new ReviewFigures(),
        new ReviewFigures())
    {
        LeftOut = 0,
        Points = [],
        Breakdown = null,
        Awaited = null,
        Given = null,
    };

    public ProjectHeaderScreenTests() =>
        Server.Answer<IReportService, WorkReport>(service => service.GetProjectAsync(0, default!, default), EMPTY_REPORT);

    public static TheoryData<string, string, string, string, bool> DeliveryTabs()
    {
        TheoryData<string, string, string, string, bool> data = new();
        (string View, string TabId, bool HasViewMenu)[] tabs =
        [
            (ProjectLink.OVERVIEW_VIEW, "view-overview", true),
            (ProjectLink.LIST_VIEW, "view-list", true),
            (ProjectLink.BOARD_VIEW, "view-board", true),
            (ProjectLink.CALENDAR_VIEW, "view-calendar", true),
            (ProjectLink.TIMELINE_VIEW, "view-timeline", true),
            (ProjectLink.DECISIONS_VIEW, "view-decisions", false),
            (ProjectLink.REPORT_VIEW, "view-report", false),
        ];

        foreach ((string code, string kind) in new (string, string)[] { ("en", "Delivery project"), ("ar", "مشروع تسليم") })
        {
            foreach ((string view, string tabId, bool hasViewMenu) in tabs)
                data.Add(code, view, tabId, kind, hasViewMenu);
        }

        return data;
    }

    public static TheoryData<string, string, string, string, string> BacklogTabs()
    {
        TheoryData<string, string, string, string, string> data = new();
        (string View, string TabId)[] tabs =
        [
            (ProjectLink.OVERVIEW_VIEW, "view-overview"),
            (ProjectLink.LIST_VIEW, "view-list"),
            (ProjectLink.BOARD_VIEW, "view-board"),
            (ProjectLink.CALENDAR_VIEW, "view-calendar"),
            (ProjectLink.DECISIONS_VIEW, "view-decisions"),
            (ProjectLink.REPORT_VIEW, "view-report"),
        ];

        foreach ((string code, string kind, string visibility) in new (string, string, string)[] { ("en", "Backlog", "Private"), ("ar", "قائمة الأعمال المؤجلة", "خاص") })
        {
            foreach ((string view, string tabId) in tabs)
                data.Add(code, view, tabId, kind, visibility);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(DeliveryTabs))]
    public void A_Delivery_project_keeps_its_header_controls_and_facts_visible_on_every_tab(string code, string view, string tabId, string kind, bool hasViewMenu)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with
        {
            Status = new ProjectStatusReadout(StatusUpdateValue.OnTrack),
            Dates = new ProjectDates(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), new DateOnly(2026, 12, 31), IsLate: false),
        });

        IRenderedComponent<ProjectPage> page = ShowWithMenuOpen(view);

        AssertHeaderControls(page, tabId);
        Assert.Contains(kind, page.Find(".page-facts").TextContent);
        Assert.Single(page.FindAll(".page-facts #project-standing"));
        Assert.Single(page.FindAll(".page-facts #project-dates-toggle"));
        Assert.Equal(hasViewMenu ? 1 : 0, page.FindAll(".view-bar #view-menu-toggle").Count);
    }

    [Theory]
    [MemberData(nameof(BacklogTabs))]
    public void A_Private_Backlog_keeps_its_header_controls_and_omits_delivery_only_facts_on_every_tab(string code, string view, string tabId, string kind, string visibility)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with
        {
            Kind = ProjectKind.Backlog,
            Visibility = ItemVisibility.Private,
        });

        IRenderedComponent<ProjectPage> page = ShowWithMenuOpen(view);

        AssertHeaderControls(page, tabId);
        Assert.Contains(kind, page.Find(".page-facts").TextContent);
        Assert.Contains(visibility, page.Find(".page-facts .badge").TextContent);
        Assert.Empty(page.FindAll("#project-standing, #project-dates-toggle, #project-dates-text, #view-timeline"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_project_is_renamed_dated_and_pinned_and_its_views_open_from_its_header(string code)
    {
        UseLanguage(code);
        NavigateToView(ProjectLink.BOARD_VIEW);
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#project-name").Click();
        Assert.Single(page.FindAll("#project-name-name"));

        page.Find("#project-dates-toggle").Click();
        Assert.Single(page.FindAll("#project-dates"));

        OpenViewMenu(page);
        Assert.Single(page.FindAll("#view-menu-panel"));

        PinSubject launch = new(PinKind.Project, DefaultServerAnswers.LAUNCH);
        Server.Answer<IPinService, IReadOnlyList<PinListing>>(service => service.GetPinsAsync(default), [PinListing.BeingPinned(launch, "Launch")]);
        page.Find($"#pin-project-{DefaultServerAnswers.LAUNCH}").Click();
        Assert.Equal("true", page.Find($"#pin-project-{DefaultServerAnswers.LAUNCH}").GetAttribute("aria-pressed"));
        Assert.Equal(launch, Assert.Single(Server.Sent<IPinService, NewPinForm>(service => service.PinAsync(default!, default))).Subject);
    }

    /// <summary>The project on <paramref name="view" /> with its menu open.</summary>
    private IRenderedComponent<ProjectPage> ShowWithMenuOpen(string view)
    {
        NavigateToView(view);
        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#project-actions-button").Click();
        return page;
    }

    /// <summary>Checks what the header holds on every tab, while the project's menu is open.</summary>
    private void AssertHeaderControls(IRenderedComponent<ProjectPage> page, string tabId)
    {
        Assert.Single(page.FindAll(".page-head > .name-tile"));
        Assert.Single(page.FindAll(".page-head-name #project-name"));
        Assert.Single(page.FindAll($".page-head-name #pin-project-{DefaultServerAnswers.LAUNCH}"));
        Assert.Single(page.FindAll(".page-head-name #project-actions-button"));
        Assert.Equal(ProjectSettingsPage.RouteOf(DefaultServerAnswers.LAUNCH), page.Find("#project-settings").GetAttribute("href"));
        Assert.Single(page.FindAll(".page-facts #owned-by"));
        Assert.Equal("true", page.Find($".view-bar #view-tabs #{tabId}").GetAttribute("aria-selected"));
        AssertFitsAPhone(page);
    }

    private void NavigateToView(string view) =>
        Services.GetRequiredService<NavigationManager>().NavigateTo(view == ProjectLink.LIST_VIEW
            ? ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)
            : $"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?{ProjectLink.VIEW_QUERY}={view}");
}
