using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Hasana.Server.Client.Undo;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class TimelineLinkTests : ProjectPageContextBase
{
    private const long SKETCH = 20;
    private const long PAINT = 21;
    private const long REVIEW = 23;
    private const long BETA = 30;
    private const long ENGINE = 50;

    private static readonly SectionView DESIGN = new(null, null,
    [
        new TaskRow(SKETCH, "Sketch the hero", WorkStatus.InProgress, 0, MONA, StartDate: new DateOnly(2026, 12, 6), DueDate: new DateOnly(2026, 12, 10)),
        new TaskRow(PAINT, "رسم الخلفية", WorkStatus.ToDo, 0, MONA, StartDate: new DateOnly(2026, 12, 15), DueDate: new DateOnly(2026, 12, 17)),
        new TaskRow(REVIEW, "Review shots", WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 12, 6)),
        new TaskRow(BETA, "Beta", WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 12, 20), IsMilestone: true),
    ]);

    private static readonly TaskRow ENGINE_ROW = new(ENGINE, "Engine upgrade", WorkStatus.InProgress, 0, StartDate: new DateOnly(2026, 11, 2), DueDate: new DateOnly(2026, 11, 5));

    private static readonly DependencyLine FITTING = new(SKETCH, PAINT, DependencyType.FinishToStart, IsInConflict: false);
    private static readonly DependencyLine BROKEN = new(SKETCH, REVIEW, DependencyType.FinishToStart, IsInConflict: true);

    private readonly StubBrowserDragging _dragging = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _feed = new();
    private readonly List<UndoOffer> _offers = [];

    public TimelineLinkTests()
    {
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IChangeFeed>(_feed);
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), new FilterChoices([], [], [], [], [], [], [], null));
        Server.Answer<IDependencyService, DateChangeResult>(service => service.SetDependencyAsync(default!, default), new DateChangeResult());
        Server.Answer<IDependencyService>(service => service.RemoveDependencyAsync(default!, default));
    }

    [Theory]
    [InlineData("en", "Dependencies", "“\u2068Sketch the hero\u2069” blocks “\u2068Review shots\u2069” · Finish to start · The dates break this dependency")]
    [InlineData("ar", "الاعتماديات", "«\u2068Sketch the hero\u2069» تعترض «\u2068Review shots\u2069» · من النهاية إلى البداية · التواريخ تخالف هذا الاعتماد")]
    public void Each_dependency_is_a_line_that_says_what_blocks_what_and_is_red_and_on_top_only_while_the_dates_break_it(string code, string group, string broken)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowWith(Links(BROKEN, FITTING));

        Assert.Equal(group, page.Find(".timeline-links").GetAttribute("aria-label"));
        Assert.Equal(["timeline-link-20-21", "timeline-link-20-23"], page.FindAll(".timeline-links [role=button]").Select(line => line.Id));
        Assert.DoesNotContain("is-broken", page.Find("#timeline-link-20-21").ClassList);
        Assert.Contains("is-broken", page.Find("#timeline-link-20-23").ClassList);
        Assert.Equal(broken, page.Find("#timeline-link-20-23 title").TextContent);
        Assert.Equal("0", page.Find("#timeline-link-20-23").GetAttribute("tabindex"));
        Assert.Empty(page.FindAll("#timeline-agenda [id^=timeline-link]"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData(DependencyType.FinishToStart, "M1598 54", "L1734 90", "M1734 90 L1728 86")]
    [InlineData(DependencyType.StartToStart, "M1428 54", "L1734 90", "M1734 90 L1728 86")]
    [InlineData(DependencyType.FinishToFinish, "M1598 54", "L1836 90", "M1836 90 L1842 86")]
    [InlineData(DependencyType.StartToFinish, "M1428 54", "L1836 90", "M1836 90 L1842 86")]
    public void A_line_runs_between_the_ends_its_type_ties_with_its_arrow_at_the_blocked_task(DependencyType type, string from, string to, string arrow)
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowWith(Links(FITTING with { Type = type }));

        string line = page.Find("#timeline-link-20-21 .timeline-link-line").GetAttribute("d")!;
        Assert.StartsWith(from, line);
        Assert.EndsWith(to, line);
        Assert.StartsWith(arrow, page.Find("#timeline-link-20-21 .timeline-link-arrow").GetAttribute("d"));
    }

    [Fact]
    public void A_line_back_in_time_goes_round_between_the_rows_and_one_to_a_milestone_ends_at_its_corner()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowWith(Links(BROKEN, new DependencyLine(SKETCH, BETA, DependencyType.FinishToStart, IsInConflict: false)));

        Assert.Equal("M1598 54 L1603 54 Q1607 54 1607 58 L1607 104 Q1607 108 1603 108 L1423 108 Q1419 108 1419 112 L1419 122 Q1419 126 1423 126 L1428 126",
            page.Find("#timeline-link-20-23 .timeline-link-line").GetAttribute("d"));
        Assert.Equal("M1598 54 L1603 54 Q1607 54 1607 58 L1607 158 Q1607 162 1611 162 L1912 162", page.Find("#timeline-link-20-30 .timeline-link-line").GetAttribute("d"));
        Assert.EndsWith("--timeline-least-bar: 8px; --timeline-diamond: 18px", page.Find("#timeline-scroll").GetAttribute("style"));
    }

    [Fact]
    public void Opening_a_task_makes_its_lines_stand_out()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowWith(Links(FITTING, new DependencyLine(REVIEW, BETA, DependencyType.FinishToStart, IsInConflict: false)));
        Assert.Empty(page.FindAll(".timeline-link.is-highlighted"));

        page.Find("#timeline-task-21").Click();

        Assert.Contains("is-highlighted", page.Find("#timeline-link-20-21").ClassList);
        Assert.DoesNotContain("is-highlighted", page.Find("#timeline-link-23-30").ClassList);
        Assert.Single(page.FindAll(".timeline-link.is-raised"));
    }

    [Fact]
    public async Task Drawing_a_line_makes_the_task_it_ends_on_wait_finish_to_start_and_offers_to_undo_the_shifts()
    {
        UseLanguage("en");
        DateChangeResult shifted = new() { UndoToken = Guid.NewGuid(), Shifted = [new ShiftedTask(PAINT, "رسم الخلفية", new DateMove(new DateOnly(2026, 12, 17), new DateOnly(2026, 12, 18)), default)] };
        Server.Answer<IDependencyService, DateChangeResult>(service => service.SetDependencyAsync(default!, default), shifted);
        Services.GetRequiredService<IUndoOffers>().Offered += RecordOffer;
        IRenderedComponent<ProjectPage> page = ShowWith(Links());
        int loads = ProjectLoads().Count;

        await page.InvokeAsync(() => _dragging.DrawAsync(new DrawnLine(SKETCH, PAINT, 400, 300)));

        DependencyForm sent = Assert.Single(Sent());
        Assert.Equal((SKETCH, (long?)PAINT, DependencyDirection.Blocking, DependencyType.FinishToStart, true), (sent.TaskId, sent.OtherTaskId, sent.Direction, sent.Type, sent.IsNoticeHeld));
        Assert.Equal(shifted.UndoToken, Assert.Single(_offers).UndoToken);
        Assert.Equal(loads + 1, ProjectLoads().Count);
    }

    [Fact]
    public async Task Drawing_with_no_shift_offers_nothing_and_leaving_the_Timeline_stops_drawing()
    {
        UseLanguage("en");
        Services.GetRequiredService<IUndoOffers>().Offered += RecordOffer;
        IRenderedComponent<ProjectPage> page = ShowWith(Links());

        await page.InvokeAsync(() => _dragging.DrawAsync(new DrawnLine(SKETCH, PAINT, 400, 300)));

        Assert.Empty(_offers);
        Assert.True(_dragging.IsTimelineOn);
        await DisposeComponentsAsync();
        Assert.False(_dragging.IsTimelineOn);
    }

    [Theory]
    [InlineData("en", Refusal.DependencyCycle, "A task cannot wait on itself, directly or through other tasks.")]
    [InlineData("ar", Refusal.DependencyCycle, "لا يمكن أن تنتظر مهمة نفسها، مباشرة أو عبر مهام أخرى.")]
    [InlineData("en", Refusal.DependencyLimitReached, "A task has at most 30 dependencies and dependents together.")]
    [InlineData("ar", Refusal.DependencyLimitReached, "للمهمة الواحدة 30 رابطًا كحد أقصى، بين ما تنتظره وما ينتظرها.")]
    public async Task A_line_the_server_refuses_says_why(string code, Refusal refusal, string words)
    {
        UseLanguage(code);
        Server.Refuse<IDependencyService, DateChangeResult>(service => service.SetDependencyAsync(default!, default), refusal);
        IRenderedComponent<ProjectPage> page = ShowWith(Links());

        await page.InvokeAsync(() => _dragging.DrawAsync(new DrawnLine(SKETCH, PAINT, 400, 300)));

        Assert.StartsWith(words, page.Find("#timeline [role=alert]").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Close")]
    [InlineData("ar", "إغلاق")]
    public async Task A_refusal_goes_when_a_line_is_started_a_card_opens_or_the_person_closes_it(string code, string close)
    {
        UseLanguage(code);
        Server.Refuse<IDependencyService, DateChangeResult>(service => service.SetDependencyAsync(default!, default), Refusal.DependencyCycle);
        IRenderedComponent<ProjectPage> page = ShowWith(Links(FITTING));

        await RefuseAsync();
        page.Find("#timeline-task-20 + .timeline-dot").TriggerEvent("onpointerdown", new PointerEventArgs());
        Assert.Empty(page.FindAll("#timeline [role=alert]"));

        await RefuseAsync();
        page.Find("#timeline-link-20-21").Click();
        Assert.Empty(page.FindAll("#timeline [role=alert]"));

        await RefuseAsync();
        IElement button = page.Find("#timeline [role=alert] button");
        Assert.Equal(close, button.GetAttribute("aria-label"));
        button.Click();
        Assert.Empty(page.FindAll("#timeline [role=alert]"));
        Assert.Equal("timeline-scroll", _elements.Focused[^1]);

        async Task RefuseAsync()
        {
            await page.InvokeAsync(() => _dragging.DrawAsync(new DrawnLine(SKETCH, REVIEW, 400, 300)));
            Assert.Single(page.FindAll("#timeline [role=alert]"));
        }
    }

    [Fact]
    public async Task Drawing_over_a_dependency_opens_it_and_leaves_its_type()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowWith(Links(FITTING with { Type = DependencyType.StartToStart }));

        await page.InvokeAsync(() => _dragging.DrawAsync(new DrawnLine(SKETCH, PAINT, 400, 300)));

        Assert.Empty(Sent());
        Assert.Single(page.FindAll("#timeline-link-card"));
    }

    [Theory]
    [InlineData("en", "“Sketch the hero” blocks “Review shots”", "The dates break this dependency", "Remove dependency")]
    [InlineData("ar", "«Sketch the hero» تعترض «Review shots»", "التواريخ تخالف هذا الاعتماد", "إزالة الاعتماد")]
    public void Clicking_a_line_opens_its_card_which_retypes_it(string code, string sentence, string conflict, string remove)
    {
        string direction = UseLanguage(code).HtmlDirection;
        IRenderedComponent<ProjectPage> page = ShowWith(Links(BROKEN));

        page.Find("#timeline-link-20-23").Click(new MouseEventArgs { ClientX = 410.6, ClientY = 220 });

        IElement card = page.Find("#timeline-link-card");
        Assert.Equal(direction, card.GetAttribute("dir"));
        Assert.Equal("--x: 410px; --y: 220px", card.ParentElement!.GetAttribute("style"));
        Assert.Equal(sentence, card.QuerySelector("p")!.TextContent.Trim());
        Assert.Contains(conflict, card.TextContent);
        Assert.Equal(remove, page.Find("#timeline-link-remove").TextContent.Trim());
        Assert.Contains("is-highlighted", page.Find("#timeline-link-20-23").ClassList);
        Assert.Contains("timeline-link-card", _elements.Focused);

        page.Pick("timeline-link-type", 2);

        DependencyForm sent = Assert.Single(Sent());
        Assert.Equal((SKETCH, (long?)REVIEW, DependencyDirection.Blocking, DependencyType.FinishToFinish, true), (sent.TaskId, sent.OtherTaskId, sent.Direction, sent.Type, sent.IsNoticeHeld));
        Assert.Empty(page.FindAll("#timeline-link-card"));
        Assert.Equal("timeline-link-20-23", _elements.Focused[^1]);
    }

    [Fact]
    public void The_card_removes_the_dependency()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowWith(Links(FITTING));

        page.Find("#timeline-link-20-21").Click();
        page.Find("#timeline-link-remove").Click();

        DependencyLinkForm sent = Assert.Single(Server.Sent<IDependencyService, DependencyLinkForm>(service => service.RemoveDependencyAsync(default!, default)));
        Assert.Equal((SKETCH, PAINT, DependencyDirection.Blocking), (sent.TaskId, sent.OtherTaskId, sent.Direction));
        Assert.Empty(page.FindAll("#timeline-link-card"));
        Assert.Equal("timeline-scroll", _elements.Focused[^1]);
    }

    [Fact]
    public void Escape_closes_the_card_and_gives_focus_back_to_the_line()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowWith(Links(FITTING));
        page.Find("#timeline-link-20-21").Click();

        page.Find("#timeline-link-card").KeyDown("Escape");

        Assert.Empty(page.FindAll("#timeline-link-card"));
        Assert.Equal("timeline-link-20-21", _elements.Focused[^1]);
    }

    [Fact]
    public async Task The_card_closes_for_good_when_its_dependency_goes_and_gives_the_chart_its_focus()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowWith(Links(FITTING));
        page.Find("#timeline-link-20-21").Click();

        await ChangeAsync(Links());

        page.WaitForAssertion(() => Assert.Empty(page.FindAll("#timeline-link-card, #timeline-link-20-21")));
        Assert.Equal("timeline-scroll", _elements.Focused[^1]);

        int focused = _elements.Focused.Count;
        await ChangeAsync(Links(FITTING));

        page.WaitForAssertion(() => Assert.Single(page.FindAll("#timeline-link-20-21")));
        Assert.Empty(page.FindAll("#timeline-link-card, .is-highlighted"));
        Assert.Equal(focused, _elements.Focused.Count);

        async Task ChangeAsync(ProjectDependencies dependencies)
        {
            DefaultServerAnswers.AnswerProject(Server, Launch(dependencies));
            await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));
        }
    }

    [Fact]
    public void A_person_who_may_change_neither_task_only_reads_the_dependency_and_has_no_dot_to_draw_from()
    {
        UseLanguage("en");
        ProjectDependencies readOnly = Links(FITTING) with { ChangeableTaskIds = new HashSet<long>() };

        IRenderedComponent<ProjectPage> page = ShowWith(readOnly);
        page.Find("#timeline-link-20-21").Click();

        Assert.Empty(page.FindAll(".timeline-dot, select#timeline-link-type, #timeline-link-remove"));
        Assert.Contains("Finish to start", page.Find("#timeline-link-card").TextContent);

        IRenderedComponent<ProjectPage> elsewhere = ShowWith(readOnly with { ChangeableTaskIds = new HashSet<long> { BETA } });
        elsewhere.Find("#timeline-link-20-21").Click();

        Assert.Empty(elsewhere.FindAll("select#timeline-link-type, #timeline-link-remove"));
    }

    [Fact]
    public void A_dot_shows_where_a_line_may_be_drawn_and_each_bar_says_whether_its_task_may_be_changed()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowWith(Links() with { ChangeableTaskIds = new HashSet<long> { BETA } });

        Assert.Equal(["20", "21", "23", "30"], page.FindAll(".timeline-row:has(.timeline-dot) [data-timeline-task]").Select(bar => bar.GetAttribute("data-timeline-task")));
        Assert.Equal(["20", "21", "23", "30"], page.FindAll(".timeline-canvas .timeline-task").Select(bar => bar.GetAttribute("data-timeline-task")));
        Assert.Equal("30", Assert.Single(page.FindAll("[data-changeable]")).GetAttribute("data-timeline-task"));
    }

    [Fact]
    public void The_only_bar_of_the_chart_has_no_dot()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, Launch(Links()) with { Sections = [new SectionView(null, null, [DESIGN.Tasks[0]])] });
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH));

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Single(page.FindAll("#timeline-task-20"));
        Assert.Empty(page.FindAll(".timeline-dot"));
    }

    [Theory]
    [InlineData("en", "Outside this project", "Drag onto another bar to make that task wait on this one")]
    [InlineData("ar", "خارج هذا المشروع", "اسحب إلى شريط آخر لتنتظر مهمته هذه المهمة")]
    public void Tasks_of_other_projects_that_block_stand_in_a_group_of_their_own_at_the_end_with_no_dot(string code, string group, string draw)
    {
        UseLanguage(code);
        ProjectDependencies outside = Links(new DependencyLine(ENGINE, SKETCH, DependencyType.FinishToStart, IsInConflict: false)) with
        {
            OutsideTasks = [ENGINE_ROW],
            ChangeableTaskIds = new HashSet<long> { SKETCH, ENGINE },
        };

        IRenderedComponent<ProjectPage> page = ShowWith(outside);

        Assert.Equal(group, page.FindAll(".timeline-canvas .timeline-section")[^1].TextContent.Trim());
        Assert.Contains(group, page.Find("#timeline-grid").TextContent);
        Assert.Equal("Engine upgrade", page.Find("#timeline-grid-task-50 button").TextContent.Trim());
        Assert.Contains("is-outside", page.Find("#timeline-task-50").ClassList);
        Assert.DoesNotContain("is-outside", page.Find("#timeline-task-20").ClassList);
        Assert.Single(page.FindAll("#timeline-link-50-20"));
        Assert.Equal(draw, page.Find("#timeline-task-20 + .timeline-dot").GetAttribute("title"));
        Assert.Empty(page.FindAll("#timeline-task-50 + .timeline-dot"));
        Assert.True(page.Find("#timeline-task-50").HasAttribute("data-changeable"));
        Assert.DoesNotContain(group, ShowWith(Links(FITTING)).Markup);
    }

    [Theory]
    [InlineData("en", "Project Payments", "Project المدفوعات")]
    [InlineData("ar", "المشروع Payments", "المشروع المدفوعات")]
    public void A_task_of_another_project_names_that_project_on_the_chart_and_in_the_grid_unless_the_reader_may_read_none(string code, string payments, string arabic)
    {
        const long freeze = 51;
        const long contract = 52;
        UseLanguage(code);
        ProjectDependencies outside = Links() with
        {
            OutsideTasks = [ENGINE_ROW, ENGINE_ROW with { Id = freeze, Name = "Checkout freeze" }, ENGINE_ROW with { Id = contract, Name = "Contract" }],
            OutsideProjectNames = new Dictionary<long, string> { [ENGINE] = "Payments", [freeze] = "المدفوعات" },
        };

        IRenderedComponent<ProjectPage> page = ShowWith(outside);

        foreach (string row in new[] { "#timeline-task", "#timeline-grid-task" })
        {
            Assert.Equal(payments, page.Find($"{row}-50 .timeline-project").TextContent.Trim());
            Assert.Equal(arabic, page.Find($"{row}-51 .timeline-project").TextContent.Trim());
            Assert.Equal("auto", page.Find($"{row}-51 .timeline-project [dir]").GetAttribute("dir"));
            Assert.Empty(page.FindAll($"{row}-52 .timeline-project"));
        }

        Assert.Equal(4, page.FindAll(".timeline-project").Count);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Waits on a Private task")]
    [InlineData("ar", "تنتظر مهمة خاصة")]
    public void A_task_that_waits_on_a_Private_one_has_a_lock_and_no_line(string code, string words)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowWith(Links() with { TaskIdsWaitingOnPrivate = [PAINT] });

        Assert.Equal(words, Assert.Single(page.FindAll(".timeline-lock")).GetAttribute("title"));
        Assert.Single(page.FindAll("#timeline-task-21 .timeline-lock"));
        Assert.Empty(page.FindAll(".timeline-link"));
    }

    private void RecordOffer(object? sender, UndoOffer offer) => _offers.Add(offer);

    private static ProjectDependencies Links(params DependencyLine[] lines) => new() { Lines = lines, ChangeableTaskIds = new HashSet<long> { SKETCH, PAINT, REVIEW, BETA } };

    private static ProjectDetail Launch(ProjectDependencies dependencies) =>
        DefaultServerAnswers.LAUNCH_DETAIL with { Dates = new ProjectDates(new DateOnly(2026, 11, 2), null, null, IsLate: false), Sections = [DESIGN], Dependencies = dependencies };

    private IReadOnlyList<DependencyForm> Sent() => Server.Sent<IDependencyService, DependencyForm>(service => service.SetDependencyAsync(default!, default));

    private IRenderedComponent<ProjectPage> ShowWith(ProjectDependencies dependencies)
    {
        DefaultServerAnswers.AnswerProject(Server, Launch(dependencies));
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH));
        return Show();
    }
}
