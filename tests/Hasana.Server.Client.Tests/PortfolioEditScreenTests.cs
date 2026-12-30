using Bunit;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What a person does to the projects of a portfolio in its list and on its timeline, which shows before the server answers.</summary>
public sealed class PortfolioEditScreenTests : LocalisedContextBase
{
    private const long SHOP = 9;
    private const string STATUS = "#portfolio-status-1";
    private const string OWNER = "#portfolio-owner-1";

    private static readonly PortfolioProjectRow LAUNCH = DefaultServerAnswers.LAUNCH_ROW with { CanEdit = true };

    private readonly StubBrowserDragging _dragging = new();

    public PortfolioEditScreenTests()
    {
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Answer(DefaultServerAnswers.ROADMAP_DETAIL with
        {
            Rollup = new PortfolioRollup(0, 1, 0, new DateOnly(2026, 12, 1)) { ProjectCount = 3, LateCount = 1, UnsaidCount = 1 },
            Projects = [LAUNCH, DefaultServerAnswers.IDEAS_ROW, LAUNCH with { ItemId = 109, ProjectId = SHOP, Name = "Shop", Headline = LAUNCH.Headline with { Status = default, TargetFinish = null, IsLate = false }, Facts = LAUNCH.Facts with { StartDate = null } }],
        });
    }

    [Theory]
    [InlineData("en", "At risk", "Off track")]
    [InlineData("ar", "معرّض للخطر", "خارج المسار")]
    public void A_status_shows_at_once_and_goes_back_when_it_is_refused(string code, string before, string after)
    {
        UseLanguage(code);
        TaskCompletionSource<long> posting = Server.Hold<IStatusUpdateService, long>(service => service.PostAsync(default!, default));
        IRenderedComponent<PortfolioPage> page = Show();

        page.Find(STATUS).Click();
        page.Find($"{STATUS}-option-2").Click();

        Assert.Equal(after, page.Find(STATUS).TextContent.Trim());
        Assert.StartsWith("1", page.Find("#standing-OffTrack").TextContent.Trim(), StringComparison.Ordinal);
        NewStatusUpdateForm sent = Assert.Single(Server.Sent<IStatusUpdateService, NewStatusUpdateForm>(service => service.PostAsync(default!, default)));
        Assert.Equal((LAUNCH.ProjectId, StatusUpdateValue.OffTrack, true), (sent.ProjectId, sent.Value, sent.ShouldKeepDraft));
        posting.SetException(new RefusedException(Refusal.ProjectChangeNotAllowed));
        page.WaitForAssertion(() => Assert.Equal(before, page.Find(STATUS).TextContent.Trim()));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Another_owner_is_named_in_place()
    {
        UseLanguage("en");
        Server.Answer<IProjectService, IReadOnlyList<PersonSummary>>(service => service.GetOwnerCandidatesAsync(0, default), [DefaultServerAnswers.OMAR]);
        Server.Hold<IProjectService>(service => service.SetOwnerAsync(default!, default));
        IRenderedComponent<PortfolioPage> page = Show();

        page.Find(OWNER).Click();
        page.Find($"{OWNER}-option-1").Click();

        Assert.Equal("Omar Salem", page.Find(OWNER).TextContent.Trim());
        ProjectOwnerForm sent = Assert.Single(Server.Sent<IProjectService, ProjectOwnerForm>(service => service.SetOwnerAsync(default!, default)));
        Assert.Equal((LAUNCH.ProjectId, (long?)DefaultServerAnswers.OMAR.Id), (sent.ProjectId, sent.PersonId));
    }

    [Fact]
    public void A_reader_who_does_not_work_on_a_project_changes_nothing_of_it()
    {
        UseLanguage("en");
        Answer(DefaultServerAnswers.ROADMAP_DETAIL);

        Assert.Empty(Show().FindAll("#portfolio-project-1 .cell-edit"));
    }

    [Fact]
    public void An_arrow_key_on_its_handle_moves_a_row_at_once()
    {
        UseLanguage("en");
        Server.Hold<IPortfolioService>(service => service.MoveItemAsync(default!, default));
        IRenderedComponent<PortfolioPage> page = Show();

        page.Find("#move-109").KeyDown("ArrowUp");

        Assert.Equal(["portfolio-project-1", "portfolio-project-9", "portfolio-project-2"], Rows(page));
        MovePortfolioItemForm sent = Assert.Single(Server.Sent<IPortfolioService, MovePortfolioItemForm>(service => service.MoveItemAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.ROADMAP, 109, 102), (sent.PortfolioId, sent.ItemId, sent.BeforeItemId));
    }

    [Fact]
    public void A_count_of_the_summary_narrows_the_rows_to_its_projects_until_it_is_pressed_again()
    {
        UseLanguage("en");
        IRenderedComponent<PortfolioPage> page = Show();

        page.Find("#standing-Late").Click();
        Assert.Equal(["portfolio-project-1"], Rows(page));
        Assert.Equal("true", page.Find("#standing-Late").GetAttribute("aria-pressed"));
        page.Find("#standing-Late").Click();

        Assert.Equal(3, Rows(page).Count);
    }

    [Theory]
    [InlineData("en", "Projects with no dates")]
    [InlineData("ar", "مشاريع بلا تواريخ")]
    public async Task The_timeline_shows_each_dated_project_with_its_milestones_and_a_bar_dragged_moves_its_dates(string code, string undated)
    {
        UseLanguage(code);
        Server.Answer<IPortfolioService, IReadOnlyList<PortfolioMilestone>>(service => service.GetMilestonesAsync(0, default),
            [new PortfolioMilestone(LAUNCH.ProjectId, new MilestoneView(41, "Beta", new DateOnly(2026, 11, 1), false, false))]);
        IRenderedComponent<PortfolioPage> page = ShowTimeline();

        Assert.Equal(["timeline-project-1"], page.FindAll(".portfolio-bar").Select(bar => bar.Id));
        Assert.Equal(ProjectLink.OverviewTaskPathOf(LAUNCH.ProjectId, 41), page.Find("#timeline-milestone-41").GetAttribute("href"));
        Assert.Equal((undated, "Shop"), (page.Find("#portfolio-undated-heading").TextContent, page.Find("#portfolio-undated-projects bdi").TextContent));
        AssertFitsAPhone(page);

        await DragFinishAsync(page);

        ProjectDatesForm sent = Assert.Single(Server.Sent<IProjectService, ProjectDatesForm>(service => service.SetDatesAsync(default!, default)));
        Assert.Equal((true, new DateOnly(2026, 12, 6)), (sent.Start is null, sent.TargetFinish?.Date));
    }

    [Theory]
    [InlineData("en", "Project dates changed", "Undo")]
    [InlineData("ar", "تغيّرت تواريخ المشروع", "تراجع")]
    public async Task A_dropped_bar_tells_the_projects_new_dates_and_Undo_puts_the_earlier_ones_back(string code, string changed, string undo)
    {
        UseLanguage(code);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<PortfolioPage> page = ShowTimeline();

        await DragFinishAsync(page);

        message.WaitForAssertion(() => Assert.Contains(changed, message.Find("#undo-message").TextContent));
        Assert.Contains(LAUNCH.Name, message.Find("#undo-message").TextContent);
        Assert.Contains("6", message.Find("#undo-project-dates").TextContent);
        Assert.Equal(undo, message.Find("#undo-button").TextContent.Trim());
        AssertFitsAPhone(message);
        message.Find("#undo-button").Click();

        message.WaitForAssertion(() => Assert.Equal([new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 1)], SentDates().Select(form => form.TargetFinish?.Date)));
        Assert.All(SentDates(), form => Assert.Null(form.Start));
        Assert.Empty(message.FindAll("#undo-message"));
    }

    [Fact]
    public async Task Dates_that_are_refused_after_a_drop_offer_no_Undo()
    {
        UseLanguage("en");
        Server.Fault<IProjectService>(service => service.SetDatesAsync(default!, default), new RefusedException(Refusal.ProjectChangeNotAllowed));
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<PortfolioPage> page = ShowTimeline();

        await DragFinishAsync(page);

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("[role=alert]")));
        message.WaitForAssertion(() => Assert.Empty(message.FindAll("#undo-message")));
    }

    [Fact]
    public void The_name_shown_while_a_bars_end_is_out_of_sight_starts_where_the_bar_does()
    {
        UseLanguage("en");

        IRenderedComponent<PortfolioPage> page = ShowTimeline();

        string start = page.Find("#timeline-project-1").GetAttribute("style")!.Split(';')[0].Replace("--x", "--bar-start", StringComparison.Ordinal);
        Assert.EndsWith(start, page.Find(".timeline-row:has(> #timeline-project-1)").GetAttribute("style"), StringComparison.Ordinal);
    }

    private async Task DragFinishAsync(IRenderedComponent<PortfolioPage> page)
    {
        TimelineDrag drop = new(LAUNCH.ProjectId, TimelineGrip.Due, TimelineDragStage.Dropped, 5, default);
        await page.InvokeAsync(() => _dragging.DragOnTimelineAsync(drop with { Stage = TimelineDragStage.Moved }));
        await page.InvokeAsync(() => _dragging.DragOnTimelineAsync(drop));
    }

    private IReadOnlyList<ProjectDatesForm> SentDates() => Server.Sent<IProjectService, ProjectDatesForm>(service => service.SetDatesAsync(default!, default));

    private IRenderedComponent<PortfolioPage> ShowTimeline()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"{PortfolioLink.PathOf(DefaultServerAnswers.ROADMAP)}?{PortfolioLink.VIEW_QUERY}={PortfolioLink.TIMELINE_VIEW}");
        return Show();
    }

    private static IReadOnlyList<string?> Rows(IRenderedComponent<PortfolioPage> page) => page.FindAll("tr[id^=portfolio-project-]").Select(row => row.Id).ToList();

    private void Answer(PortfolioDetail detail) => Server.Answer<IPortfolioService, PortfolioDetail>(service => service.GetPortfolioAsync(0, default), detail);

    private IRenderedComponent<PortfolioPage> Show() => Render<PortfolioPage>(parameters => parameters.Add(page => page.PortfolioId, DefaultServerAnswers.ROADMAP));
}
