using System.Globalization;
using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class TimelineAgendaTests : ProjectPageContextBase
{
    private const long SKETCH = 20;
    private const long PAINT = 21;
    private const long INK = 22;
    private const long BETA = 23;
    private const long SOMEDAY = 24;
    private const long ASKED = 25;
    private const long LAUNCH_PARTY = 26;
    private const long RIG = 27;
    private const long POLISH = 5;

    private static readonly SectionView DESIGN = new(null, null,
    [
        new TaskRow(SKETCH, "Sketch the hero", WorkStatus.InProgress, 0, MONA, StartDate: new DateOnly(2026, 12, 8), DueDate: new DateOnly(2026, 12, 22), PushCount: 2),
        new TaskRow(SOMEDAY, "Someday", WorkStatus.ToDo, 0),
        new TaskRow(PAINT, "رسم الخلفية", WorkStatus.InReview, 0, StartDate: new DateOnly(2026, 11, 30), DueDate: new DateOnly(2026, 12, 7), IsPaused: true),
    ]);

    private static readonly SectionView POLISHING = new(POLISH, "Polish",
    [
        new TaskRow(INK, "Ink the hero", WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 12, 6), IsLate: true),
        new TaskRow(BETA, "Beta", WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 12, 23), IsMilestone: true),
        new TaskRow(ASKED, "Frame the page", WorkStatus.ToDo, 0, IsInIntake: true),
        new TaskRow(LAUNCH_PARTY, "Launch party", WorkStatus.ToDo, 0, IsMilestone: true),
        new TaskRow(RIG, "Rig", WorkStatus.Done, 0, DueDate: new DateOnly(2026, 11, 5)),
    ]);

    private static readonly ProjectDetail LAUNCH = DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [DESIGN, POLISHING], Dependencies = BlockedInConflict(SKETCH) };

    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _feed = new();

    public TimelineAgendaTests()
    {
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IChangeFeed>(_feed);
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), new FilterChoices([], [], [], [], [], [], [], null));
    }

    [Theory]
    [InlineData("en", "Week of {0}", "This week", "Unscheduled")]
    [InlineData("ar", "أسبوع {0}", "هذا الأسبوع", "غير مجدولة")]
    public void The_agenda_lists_the_weeks_in_order_with_each_task_in_every_week_it_runs_and_the_unscheduled_last(string code, params string[] texts)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH);

        DateOnly[] weeks = [new(2026, 11, 1), new(2026, 11, 29), new(2026, 12, 6), new(2026, 12, 13), new(2026, 12, 20)];
        Assert.Equal([.. weeks.Select(week => string.Format(texts[0], week.ToString("d MMM", CultureInfo.CurrentCulture))), texts[2]], page.FindAll("#timeline-agenda .agenda-heading").Select(heading => heading.FirstChild!.TextContent.Trim()));
        Assert.Equal(texts[1], page.Find("#agenda-week-2026-12-06 h2[aria-current=date] .badge").TextContent);
        Assert.Single(page.FindAll("#timeline-agenda [aria-current=date], #timeline-agenda h2 .badge"), heading => heading.LocalName == "h2");
        Assert.Equal(["Rig"], Names(page, "agenda-week-2026-11-01"));
        Assert.Equal(["رسم الخلفية"], Names(page, "agenda-week-2026-11-29"));
        Assert.Equal(["رسم الخلفية", "Ink the hero", "Sketch the hero"], Names(page, "agenda-week-2026-12-06"));
        Assert.Equal(["Sketch the hero"], Names(page, "agenda-week-2026-12-13"));
        Assert.Equal(["Sketch the hero", "Beta"], Names(page, "agenda-week-2026-12-20"));
        Assert.Equal(["Someday", "Frame the page", "Launch party"], Names(page, "agenda-unscheduled"));
        Assert.Equal("agenda-unscheduled", page.Find("#timeline-agenda").LastElementChild!.Id);
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Each_task_has_its_dates_and_a_bar_on_the_days_it_runs_in_that_week_left_to_right_in_every_language(string code)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH);

        string dates = $"8 – {Written(new DateOnly(2026, 12, 22))}";
        foreach ((string week, string place) in new[] { ("2026-12-06", "--day: 2; --days: 5"), ("2026-12-13", "--day: 0; --days: 7"), ("2026-12-20", "--day: 0; --days: 3") })
        {
            Assert.Equal(dates, page.Find($"#agenda-week-{week}-task-20 .agenda-dates").TextContent);
            Assert.Equal(place, page.Find($"#agenda-week-{week}-task-20 .timeline-bar").GetAttribute("style"));
        }

        Assert.Equal("--day: 0; --days: 1", page.Find("#agenda-week-2026-12-06-task-22 .timeline-bar").GetAttribute("style"));
        Assert.Equal("--day: 3; --days: 1", page.Find("#agenda-week-2026-12-20-task-23 .timeline-bar").GetAttribute("style"));
        Assert.All(page.FindAll(".agenda-track"), track => Assert.Equal("ltr", track.GetAttribute("dir")));
    }

    [Theory]
    [InlineData("en", "Its dates break a dependency on a task it waits on")]
    [InlineData("ar", "تواريخها تخالف اعتمادها على مهمة تنتظرها")]
    public void A_task_in_conflict_says_so_in_each_of_its_weeks(string code, string reason)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH);

        Assert.True(ProjectLoads()[^1].ShouldReadDependencies);
        Assert.Equal(["agenda-week-2026-12-06-task-20", "agenda-week-2026-12-13-task-20", "agenda-week-2026-12-20-task-20"], page.FindAll(".agenda-conflict").Select(mark => mark.Closest("button")!.Id));
        Assert.All(page.FindAll(".agenda-conflict"), mark => Assert.Equal(reason, mark.TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "No due date", "In intake: dated once the team commits", "No date", "Milestone")]
    [InlineData("ar", "بدون تاريخ استحقاق", "في طلبات الفريق: يُحدَّد تاريخها حين يلتزم الفريق", "بلا تاريخ", "معلم")]
    public void An_unscheduled_task_says_why_it_has_no_date_and_has_no_bar(string code, params string[] texts)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH);

        Assert.Equal(texts[..3], page.FindAll("#agenda-unscheduled .agenda-dates").Select(text => text.TextContent.Trim()));
        Assert.Empty(page.FindAll("#agenda-unscheduled .agenda-track"));
        Assert.Contains(texts[3], page.Find("#agenda-unscheduled-task-26").TextContent);
    }

    [Theory]
    [InlineData("en", "Due date paused", "Late", "Done")]
    [InlineData("ar", "تاريخ الاستحقاق متوقف مؤقتًا", "متأخرة", "تم")]
    public void A_task_has_its_assignee_and_the_states_and_badges_its_bar_has_on_the_chart(string code, string paused, string late, string done)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH);

        Assert.Contains("is-paused", page.Find("#agenda-week-2026-12-06-task-21").ClassList);
        Assert.Contains(paused, page.Find("#agenda-week-2026-12-06-task-21").TextContent);
        Assert.Contains("is-late", page.Find("#agenda-week-2026-12-06-task-22").ClassList);
        Assert.Contains(late, page.Find("#agenda-week-2026-12-06-task-22").TextContent);
        Assert.Contains("is-milestone", page.Find("#agenda-week-2026-12-20-task-23").ClassList);
        Assert.Contains("is-completed", page.Find("#agenda-week-2026-11-01-task-27").ClassList);
        Assert.Contains(done, page.Find("#agenda-week-2026-11-01-task-27").TextContent);
        Assert.Equal("Mona Al-Saud", page.Find("#agenda-week-2026-12-06-task-20 .avatar-initials").GetAttribute("aria-label"));
        Assert.Contains(code == "en" ? "2" : "مرتين", page.Find("#agenda-week-2026-12-06-task-20 .badge").TextContent);
    }

    [Theory]
    [InlineData("#agenda-week-2026-12-13-task-20", 3)]
    [InlineData("#agenda-unscheduled-task-25", 1)]
    public void Tapping_a_task_opens_its_pane_and_marks_it_wherever_it_is_listed(string target, int marks)
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH);

        page.Find(target).Click();

        Assert.Single(page.FindAll("#task-pane-heading"));
        Assert.Equal(0, _elements.Selections);
        Assert.Equal(marks, page.FindAll("#timeline-agenda .agenda-task[aria-current=true]").Count);
        Assert.Empty(page.FindAll("#timeline-agenda [data-drag-id], #timeline-agenda [draggable], #timeline-agenda input"));
    }

    [Fact]
    public async Task It_opens_on_this_week_and_a_live_update_leaves_it_where_it_is()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH);

        Assert.Single(_elements.Opened, "timeline-agenda");
        Assert.Equal("agenda-week-2026-12-06", OpeningOf(page));

        TaskRow moved = new(INK, "Ink the hero", WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 12, 29));
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Sections = [new SectionView(null, null, [moved])], Dependencies = BlockedInConflict(INK) });
        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        page.WaitForAssertion(() => Assert.Single(page.FindAll("#agenda-week-2026-12-27-task-22 .agenda-conflict")));
        Assert.Single(_elements.Opened, "timeline-agenda");
    }

    [Fact]
    public async Task With_no_dated_task_at_first_it_opens_on_the_first_that_comes()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH with { Sections = [] });
        Assert.Null(OpeningOf(page));

        DefaultServerAnswers.AnswerProject(Server, LAUNCH);
        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        page.WaitForAssertion(() => Assert.Equal("agenda-week-2026-12-06", OpeningOf(page)));
        Assert.Single(_elements.Opened, "timeline-agenda");
    }

    [Theory]
    [InlineData(2026, 12, 29, "agenda-week-2026-12-27")]
    [InlineData(2026, 11, 5, "agenda-week-2026-11-01")]
    public void With_nothing_this_week_it_opens_on_the_next_week_with_a_task_or_else_the_last(int year, int month, int day, string week)
    {
        UseLanguage("en");
        TaskRow[] tasks = [new(RIG, "Rig", WorkStatus.Done, 0, DueDate: new DateOnly(2026, 10, 5)), new(INK, "Ink the hero", WorkStatus.ToDo, 0, DueDate: new DateOnly(year, month, day))];

        Assert.Equal(week, OpeningOf(ShowWith(LAUNCH with { Sections = [new SectionView(null, null, tasks)] })));
    }

    [Theory]
    [InlineData("en", "No tasks with a date to show.")]
    [InlineData("ar", "لا توجد مهام لها تاريخ لعرضها.")]
    public void With_no_dated_task_it_says_so_above_the_unscheduled_ones(string code, string empty)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH with { Sections = [new SectionView(null, null, [new TaskRow(SOMEDAY, "Someday", WorkStatus.ToDo, 0)])] });

        Assert.Equal(empty, page.Find("#agenda-empty").TextContent.Trim());
        Assert.Equal(["Someday"], Names(page, "agenda-unscheduled"));
        Assert.Empty(ShowWith(LAUNCH with { Sections = [] }).FindAll("#agenda-unscheduled"));
        Assert.Empty(ShowWith(LAUNCH).FindAll("#agenda-empty"));
    }

    [Theory]
    [InlineData("2030-03-01", "2030-06-01", 14)]
    [InlineData("2026-11-01", "2029-11-01", 157)]
    [InlineData("9999-12-01", "9999-12-31", 5)]
    public void A_task_of_up_to_three_years_is_listed_in_all_its_weeks_however_far_from_now(string start, string due, int weeks)
    {
        UseLanguage("en");
        TaskRow far = new(41, "Far", WorkStatus.ToDo, 0, StartDate: DateOnly.Parse(start, CultureInfo.InvariantCulture), DueDate: DateOnly.Parse(due, CultureInfo.InvariantCulture));

        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH with { Sections = [new SectionView(null, null, [far])] });

        Assert.Equal(weeks, page.FindAll("#timeline-agenda section").Count);
    }

    [Fact]
    public async Task A_task_that_runs_for_centuries_is_listed_when_it_starts_when_it_is_due_and_in_the_weeks_around_now()
    {
        UseLanguage("en");
        TaskRow[] far =
        [
            new(41, "Long haul", WorkStatus.ToDo, 0, StartDate: new DateOnly(1, 1, 1), DueDate: new DateOnly(9999, 12, 31)),
            new(42, "Next century", WorkStatus.ToDo, 0, DueDate: new DateOnly(2126, 12, 8)),
        ];

        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH with { Sections = [new SectionView(null, null, far)] });
        await _elements.NearAllAsync();

        string[] weeks = page.FindAll("#timeline-agenda section").Select(week => week.Id!).ToArray();
        Assert.Equal(("agenda-week-0001-01-01", "agenda-week-9999-12-26"), (weeks[0], weeks[^1]));
        Assert.Equal("--day: 0; --days: 6", page.Find("#agenda-week-9999-12-26-task-41 .timeline-bar").GetAttribute("style"));
        Assert.Equal("--day: 1; --days: 6", page.Find("#agenda-week-0001-01-01-task-41 .timeline-bar").GetAttribute("style"));
        Assert.Contains("agenda-week-2026-12-06", weeks);
        Assert.Single(page.FindAll("[id^=agenda-week-2126][id$=task-42]"));
        Assert.Equal(("agenda-week-2023-12-03", "agenda-week-2029-12-02"), (weeks[1], weeks[^3]));
        Assert.Equal(1 + 314 + 1 + 1, weeks.Length);
    }

    /// <summary>What a project whose dates break a dependency of the task on another answers.</summary>
    private static ProjectDependencies BlockedInConflict(long taskId) => new() { Lines = [new DependencyLine(RIG, taskId, DependencyType.FinishToStart, IsInConflict: true)] };

    /// <summary>The id of the week the agenda scrolls to when it is first in sight; null for none.</summary>
    private static string? OpeningOf(IRenderedComponent<ProjectPage> page) => page.Find("#timeline-agenda").GetAttribute("data-opens-on");

    /// <summary>The names of the tasks listed in a week, or among the unscheduled ones, in order.</summary>
    private static IEnumerable<string> Names(IRenderedComponent<ProjectPage> page, string sectionId) =>
        page.FindAll($"#{sectionId} .timeline-task-name").Select(name => name.TextContent.Trim());

    private IRenderedComponent<ProjectPage> ShowWith(ProjectDetail detail)
    {
        DefaultServerAnswers.AnswerProject(Server, detail);
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH));
        return Show();
    }
}
