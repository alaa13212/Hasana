using AngleSharp.Dom;
using Bunit;
using Hasana.Application.ActivityGrids;
using Hasana.Application.Goals;
using Hasana.Application.HomePages;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Goals;
using Hasana.Domain.HomePages;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.ActivityGrids;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What the Projects, Upcoming deadlines, Finished work and Recent activity Widgets of the Home page show and open.</summary>
public sealed class HomeTeamWidgetScreenTests : LocalisedContextBase
{
    private const long TASK = 41;
    private const long GOAL = 7;

    private static readonly DateOnly TODAY = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime);
    private static readonly PersonSummary MONA = PersonSummary.Named(3, "Mona Al-Saud");
    private static readonly ActorSummary BY_MONA = new(3, "Mona Al-Saud", ActorKind.Person);

    public static TheoryData<string, string, string[]> Told => new()
    {
        {
            "en", "Show each of them: Mona Al-Saud completed 6 tasks in Website",
            [
                "Mona Al-Saud completed Sketch the hero in Website", "Mona Al-Saud posted “Week 12” in Launch: At risk", "Mona Al-Saud moved the target finish of Launch from 24 Dec 2020 to 5 Jan 2021",
                "Mona Al-Saud closed the goal Grow signups as Achieved", "Mona Al-Saud completed 6 tasks in Website",
            ]
        },
        {
            "ar", "عرض كل منها: Mona Al-Saud أكمل 6 مهام في Website",
            [
                "Mona Al-Saud أكمل Sketch the hero في Website", "Mona Al-Saud نشر «Week 12» في Launch: معرّض للخطر", "Mona Al-Saud نقل موعد الانتهاء المستهدف للمشروع Launch من",
                "Mona Al-Saud أغلق الهدف Grow signups بنتيجة «تحقق»", "Mona Al-Saud أكمل 6 مهام في Website",
            ]
        },
    };

    private readonly StubBrowserElements _elements = new();

    public HomeTeamWidgetScreenTests() => Services.AddSingleton<IBrowserElements>(_elements);

    [Theory]
    [InlineData("en", "Off track", "Status late", "Late", "Next milestone", "{0} of {1} tasks completed", "2 private projects", "Backlog · \u2068Engineering\u2069", "Project owner")]
    [InlineData("ar", "خارج المسار", "تحديث الحالة متأخر", "متأخر", "المعلم التالي", "اكتمل {0} من {1} من المهام", "مشروعان خاصان", "قائمة الأعمال المؤجلة · \u2068Engineering\u2069", "مالك المشروع")]
    public void Projects_say_how_each_is_going_and_end_with_the_private_ones_as_a_number(string code, string offTrack, string statusLate, string late, string milestone, string progress, string privateCount, string backlog, string owner)
    {
        UseLanguage(code);
        Server.Answer<IWidgetProjectsService, WidgetProjects>(service => service.GetAsync(default!, default), new WidgetProjects(true, [Troubled(), Backlog()], 2, 2));

        IRenderedComponent<Home> home = ShowOnly(WidgetKind.Projects);

        IElement row = home.Find($"#project-row-{DefaultServerAnswers.LAUNCH}");
        Assert.Equal(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH), row.QuerySelector(".row-link")!.GetAttribute("href"));
        Assert.Equal((offTrack, statusLate, late), (Text(row, ".status-badge"), Text(row, ".status-late"), Text(row, ".project-late")));
        Assert.Equal(("Week 12", ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH)), (Text(row, ".project-update-title"), row.QuerySelector(".project-update-title")!.GetAttribute("href")));
        Assert.Equal(string.Format(null, progress, 4, 10), row.QuerySelector(".progress-figure")!.GetAttribute("title"));
        Assert.Equal(("Beta", Home.PathOf(TASK)), (Text(row, ".project-milestone-name"), row.QuerySelector(".project-milestone-name")!.GetAttribute("href")));
        Assert.Equal("Mona Al-Saud", row.QuerySelector(".project-owner [role=img]")!.GetAttribute("aria-label"));
        Assert.Equal(owner, Text(row, ".project-owner .sr-only"));
        Assert.Contains(milestone, home.FindAll(".item-table-head span").Select(heading => heading.TextContent.Trim()));
        Assert.Equal(backlog, Text(home.Find($"#project-row-{DefaultServerAnswers.IDEAS}"), ".project-about"));
        Assert.Equal(Home.PathOf(TASK), home.Find($"#project-row-{DefaultServerAnswers.IDEAS} .headline-oldest a").GetAttribute("href"));
        Assert.Equal(privateCount, home.Find("#projects-private").TextContent.Trim());
        AssertFitsAPhone(home);
    }

    [Fact]
    public void Show_all_reads_the_projects_left_out_and_moves_on_to_the_first_of_them()
    {
        WidgetProjectRow[] all = Enumerable.Range(1, 12).Select(id => Troubled() with { ProjectId = id, Name = $"Project {id}" }).ToArray();
        Server.Answer<IWidgetProjectsService, WidgetProjectsQuery, WidgetProjects>(service => service.GetAsync(default!, default), query => new WidgetProjects(true, query.IsWhole ? all : all[..10], 12, 0));
        IRenderedComponent<Home> home = ShowOnly(WidgetKind.Projects);
        Assert.Equal(10, home.FindAll("#project-rows > li").Count);

        home.Find("#projects-all").Click();

        Assert.Equal(12, home.FindAll("#project-rows > li").Count);
        Assert.Equal("project-11-link", _elements.Focused[^1]);
        Assert.Empty(home.FindAll("#projects-all"));
    }

    [Theory]
    [InlineData("en", "Milestone", "Target finish", "Goal period ends", "1 late", "1 private deadline", "2 private deadlines")]
    [InlineData("ar", "معلم", "موعد الانتهاء المستهدف", "نهاية فترة الهدف", "موعد متأخر واحد", "موعد خاص واحد", "موعدان خاصان")]
    public void Deadlines_say_what_is_due_and_whose_it_is_under_a_line_that_opens_what_is_late(string code, string milestone, string target, string period, string lateLine, string privateCount, string latePrivate)
    {
        UseLanguage(code);
        AnswerDeadlines();

        IRenderedComponent<Home> home = ShowOnly(WidgetKind.UpcomingDeadlines);

        IElement[] rows = home.FindAll("#deadline-list > li").ToArray();
        Assert.Equal(["Sketch the hero", "Beta", "Launch", "Grow signups"], rows.Select(row => Text(row, ".row-link")));
        Assert.Equal([milestone, target, period], rows[1..].Select(row => Text(row, ".home-cue")));
        Assert.Equal([Home.PathOf(TASK), Home.PathOf(TASK + 1), ProjectLink.PathOf(DefaultServerAnswers.LAUNCH), GoalLink.PathOf(GOAL)], rows.Select(row => row.QuerySelector(".row-link")!.GetAttribute("href")));
        Assert.Equal(["Mona Al-Saud", "Art", "Mona Al-Saud", "Art"], rows.Select(row => Text(row, ".deadline-whose .truncate")));
        Assert.Equal("Website", Text(rows[0], ".deadline-place"));
        Assert.Equal(privateCount, home.Find("#deadlines-private").TextContent.Trim());
        Assert.Empty(home.FindAll("#late-deadline-list"));

        IElement line = home.Find("#deadlines-late");
        Assert.Equal((lateLine, "false"), (line.TextContent.Trim(), line.GetAttribute("aria-expanded")));
        line.Click();

        Assert.Equal("Missed", Text(home.Find("#late-deadline-list > li"), ".row-link"));
        Assert.Equal(latePrivate, home.Find("#late-deadlines-private").TextContent.Trim());
        AssertFitsAPhone(home);
        home.Find("#deadlines-late").Click();
        Assert.Empty(home.FindAll("#late-deadline-list"));
    }

    [Fact]
    public void A_task_is_completed_from_its_deadline_and_closing_its_pane_returns_to_it()
    {
        AnswerDeadlines();
        IRenderedComponent<Home> home = ShowOnly(WidgetKind.UpcomingDeadlines);

        home.Find($"#deadline-check-{TASK}").Click();

        Assert.Equal((TASK, WorkStatus.Done), Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)).Select(form => (form.TaskId, form.Status)).Single());
        Assert.Equal(2, Server.CallsTo<IWidgetDeadlinesService>(service => service.GetAsync(default!, default)).Count());

        home.Find($"#deadline-task-{TASK}").Click();
        Services.GetRequiredService<NavigationManager>().NavigateTo(Home.PathOf(TASK));
        Assert.Contains("task-row-open", home.Find($"#deadline-task-{TASK}-row").ClassList);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/");

        home.WaitForAssertion(() => Assert.Equal($"deadline-task-{TASK}", _elements.Focused[^1]));
    }

    [Theory]
    [InlineData("en", "Finished work", "Finished work will fill this in, day by day.")]
    [InlineData("ar", "العمل المنجز", "سيملأ العمل المنجز هذه المربعات يومًا بعد يوم.")]
    public void The_organisations_squares_say_on_its_first_day_what_will_fill_them_and_keep_a_whole_row(string code, string heading, string words)
    {
        UseLanguage(code);

        IRenderedComponent<Home> home = ShowOnly(WidgetKind.ActivityGrid);

        Assert.Equal((heading, words), (home.Find("#activity-grid h2").TextContent.Trim(), home.Find("#activity-grid-facts").TextContent.Trim()));
        Assert.NotEmpty(home.FindAll("button.activity-day"));
        Assert.Equal(ActivityGridSubject.Organisation, Server.Sent<IActivityGridService, ActivityGridQuery>(service => service.GetAsync(default!, default)).Single().Subject);
        home.Find("#widget-activitygrid-actions-button").Click();
        Assert.NotNull(home.Find("#widget-activitygrid-remove"));
        Assert.Empty(home.FindAll("#widget-activitygrid-half, #widget-activitygrid-full"));
        AssertFitsAPhone(home);
    }

    [Fact]
    public void A_day_of_the_squares_opens_beside_the_page_with_its_tasks_and_closing_it_returns_to_the_squares()
    {
        Server.Answer<IActivityGridService, ActivityGridDayView>(service => service.GetDayAsync(default!, default),
            new ActivityGridDayView([new FinishedWorkView(FinishedWorkKind.TaskClosed, BY_MONA, DefaultServerAnswers.POSTED, "Sketch the hero") { TaskId = TASK, Path = "/projects/1", Status = WorkStatus.Done }], false, 0));
        IRenderedComponent<Home> home = ShowOnly(WidgetKind.ActivityGrid);

        home.FindAll("button.activity-day")[^1].Click();

        Assert.Equal(Home.PathOf(TASK), home.Find("#finished-work-pane #activity-grid-items a:not([href^='/people'])").GetAttribute("href"));
        Assert.Empty(home.FindAll("#activity-grid-day"));
        Assert.Equal("true", home.FindAll("button.activity-day")[^1].GetAttribute("aria-expanded"));
        Assert.Equal(FinishedWorkPane.CLOSE_ID, _elements.Focused[^1]);

        home.Find($"#{FinishedWorkPane.CLOSE_ID}").Click();

        Assert.Empty(home.FindAll("#finished-work-pane"));
        home.FindAll("button.activity-day")[^1].Click();
        home.Find("#add-widget").Click();
        Assert.Empty(home.FindAll("#finished-work-pane"));
        Assert.NotNull(home.Find("#add-widget-pane"));
    }

    [Theory]
    [MemberData(nameof(Told))]
    public void Recent_activity_tells_who_did_what_and_opens_repeats_in_place(string code, string buttonName, string[] told)
    {
        UseLanguage(code);
        RecentActivityItem done = Completed(1);
        RecentActivityItem[] items =
        [
            done,
            new(RecentActivityKind.StatusUpdatePosted, 2, BY_MONA, DefaultServerAnswers.POSTED, "Launch") { Path = "/projects/1", UpdateTitle = "Week 12", Status = StatusUpdateValue.AtRisk },
            new(RecentActivityKind.TargetFinishMoved, 3, BY_MONA, DefaultServerAnswers.POSTED, "Launch") { Path = "/projects/1", From = new DateOnly(2020, 12, 24), To = new DateOnly(2021, 1, 5) },
            new(RecentActivityKind.GoalClosed, 4, BY_MONA, DefaultServerAnswers.POSTED, "Grow signups") { Path = GoalLink.PathOf(GOAL), GoalStatus = GoalStatus.Achieved },
            done with { EntryId = 5, Count = 6 },
        ];
        Server.Answer<IRecentActivityService, RecentActivityQuery, RecentActivity>(service => service.GetAsync(default!, default), query => new RecentActivity(true, items, query.Count <= 10));
        Server.Answer<IRecentActivityService, IReadOnlyList<RecentActivityItem>>(service => service.GetRepeatsAsync(default!, default), [done, done with { EntryId = 6, Name = "Paint the hero", TaskId = TASK + 1 }]);

        IRenderedComponent<Home> home = ShowOnly(WidgetKind.RecentActivity);

        string[] lines = home.FindAll("#recent-items .recent-line > .activity-text").Select(line => string.Join(' ', line.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))).ToArray();
        Assert.All(lines.Zip(told), pair => Assert.StartsWith(pair.Second[..^4], pair.First));
        Assert.Equal(told.Length, lines.Length);
        Assert.Equal(Home.PathOf(TASK), home.FindAll("#recent-items .activity-text a")[1].GetAttribute("href"));

        IElement button = home.Find("#recent-taskcompleted-5");
        Assert.Equal(buttonName, button.GetAttribute("aria-label")!.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty));
        Assert.Contains("\u2068Mona Al-Saud\u2069", button.GetAttribute("aria-label"));
        Assert.Contains("\u2068Website\u2069", button.GetAttribute("aria-label"));
        button.Click();

        Assert.Equal(["Sketch the hero", "Paint the hero"], home.FindAll(".recent-repeats a").Select(link => link.TextContent));
        AssertFitsAPhone(home);

        home.Find("#recent-activity-more").Click();

        Assert.Equal([10, 20], Server.Sent<IRecentActivityService, RecentActivityQuery>(service => service.GetAsync(default!, default)).Select(query => query.Count));
        Assert.Empty(home.FindAll("#recent-activity-more"));
    }

    [Theory]
    [InlineData("en", "None of these are left.")]
    [InlineData("ar", "لم يبقَ شيء منها.")]
    public void An_open_line_of_repeats_follows_what_is_done_meanwhile_and_says_when_nothing_is_left(string code, string noneLeft)
    {
        UseLanguage(code);
        AnswerDeadlines();
        RecentActivityItem[] each = Enumerable.Range(1, 3).Select(id => Completed(id) with { Name = $"Task {id}" }).ToArray();
        List<RecentActivityItem> left = [.. each];
        Server.Answer<IRecentActivityService, RecentActivity>(service => service.GetAsync(default!, default), () => new RecentActivity(true, [each[0] with { Count = Math.Max(left.Count, 2) }], false));
        Server.Answer<IRecentActivityService, IReadOnlyList<RecentActivityItem>>(service => service.GetRepeatsAsync(default!, default), () => left.ToArray());
        IRenderedComponent<Home> home = ShowOnly(WidgetKind.UpcomingDeadlines, WidgetKind.RecentActivity);
        home.Find("#recent-taskcompleted-1").Click();
        Assert.Equal(3, home.FindAll(".recent-repeats > li").Count);

        left.Clear();
        home.Find($"#deadline-check-{TASK}").Click();

        Assert.Equal(noneLeft, home.Find(".recent-repeats").TextContent.Trim());
        Assert.Empty(home.FindAll(".recent-repeats > li"));
    }

    [Fact]
    public void Closing_a_task_returns_to_the_activity_or_oldest_task_it_was_opened_from()
    {
        Server.Answer<IWidgetProjectsService, WidgetProjects>(service => service.GetAsync(default!, default), new WidgetProjects(true, [Backlog()], 1, 0));
        Server.Answer<IRecentActivityService, RecentActivity>(service => service.GetAsync(default!, default), new RecentActivity(true, [Completed(1), Completed(2) with { Count = 2 }], false));
        Server.Answer<IRecentActivityService, IReadOnlyList<RecentActivityItem>>(service => service.GetRepeatsAsync(default!, default), [Completed(2), Completed(3)]);
        IRenderedComponent<Home> home = ShowOnly(WidgetKind.Projects, WidgetKind.RecentActivity);
        home.Find("#recent-taskcompleted-2").Click();

        foreach (string linkId in new[] { "recent-taskcompleted-1-link", "recent-taskcompleted-3-link", $"project-{DefaultServerAnswers.IDEAS}-oldest" })
        {
            home.Find($"#{linkId}").Click();
            Services.GetRequiredService<NavigationManager>().NavigateTo(Home.PathOf(TASK));
            Services.GetRequiredService<NavigationManager>().NavigateTo("/");

            home.WaitForAssertion(() => Assert.Equal(linkId, _elements.Focused[^1]));
        }
    }

    [Fact]
    public void A_task_completed_on_the_page_leaves_the_organisations_squares_as_they_were_read()
    {
        AnswerDeadlines();
        IRenderedComponent<Home> home = ShowOnly(WidgetKind.UpcomingDeadlines, WidgetKind.ActivityGrid);

        home.Find($"#deadline-check-{TASK}").Click();

        Assert.Equal(2, Server.CallsTo<IWidgetDeadlinesService>(service => service.GetAsync(default!, default)).Count());
        Assert.Single(Server.CallsTo<IActivityGridService>(service => service.GetAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "Pick any teams to see their projects here.", "Pick any teams to see their deadlines here.", "Pick any teams to see their activity here.")]
    [InlineData("ar", "اختر أي فرق لترى مشاريعها هنا.", "اختر أي فرق لترى مواعيدها هنا.", "اختر أي فرق لترى نشاطها هنا.")]
    public void Each_Widget_about_teams_asks_someone_in_none_to_pick_some_and_sends_the_teams_picked(string code, params string[] words)
    {
        UseLanguage(code);
        Server.Answer<IWidgetProjectsService, WidgetProjects>(service => service.GetAsync(default!, default), new WidgetProjects(false, [], 0, 0));
        Server.Answer<IWidgetDeadlinesService, WidgetDeadlines>(service => service.GetAsync(default!, default), new WidgetDeadlines(false, [], 0, 0, 0));
        Server.Answer<IRecentActivityService, RecentActivity>(service => service.GetAsync(default!, default), new RecentActivity(false, [], false));

        IRenderedComponent<Home> home = ShowOnly(WidgetKind.Projects, WidgetKind.UpcomingDeadlines, WidgetKind.RecentActivity);

        Assert.Equal(words, home.FindAll(".widget .empty-line").Select(line => line.TextContent.Trim()));
        Assert.Equal(3, home.FindAll(".widget-teams").Count);
        Assert.Equal(["projects", "deadlines", "recent-activity"], home.FindAll(".is-quiet").Select(widget => widget.Id));
    }

    [Fact]
    public void A_Widget_whose_teams_have_only_private_things_counts_them_and_does_not_say_there_is_nothing()
    {
        Server.Answer<IWidgetProjectsService, WidgetProjects>(service => service.GetAsync(default!, default), new WidgetProjects(true, [], 0, 1));
        Server.Answer<IWidgetDeadlinesService, WidgetDeadlines>(service => service.GetAsync(default!, default), new WidgetDeadlines(true, [], 0, 3, 3));

        IRenderedComponent<Home> home = ShowOnly(WidgetKind.Projects, WidgetKind.UpcomingDeadlines);
        home.Find("#deadlines-late").Click();

        Assert.Empty(home.FindAll(".widget .empty-line"));
        Assert.Empty(home.FindAll(".is-quiet"));
        Assert.Equal(["1 private project", "3 private deadlines", "3 private deadlines"], home.FindAll("#projects-private, #late-deadlines-private, #deadlines-private").Select(line => line.TextContent.Trim()));
    }

    [Fact]
    public void A_refused_read_is_told_in_the_Widget_it_is_about()
    {
        Server.Refuse<IWidgetDeadlinesService, WidgetDeadlines>(service => service.GetAsync(default!, default), Refusal.PersonDeactivated);

        IRenderedComponent<Home> home = ShowOnly(WidgetKind.Projects, WidgetKind.UpcomingDeadlines);

        Assert.NotNull(home.Find("#deadlines [role=alert]"));
        Assert.Empty(home.FindAll("#projects [role=alert]"));
    }

    private static string? Text(IElement within, string selector) => within.QuerySelector(selector)?.TextContent.Trim();

    private static WidgetProjectRow Troubled() => new(DefaultServerAnswers.LAUNCH, "Launch", "Art",
        new ProjectHeadline(ProjectKind.Delivery, false, 10, 4, new ProjectStatusReadout(StatusUpdateValue.OffTrack, IsLate: true), TODAY.AddDays(-2), true, null),
        new PortfolioProjectFacts(MONA, new MilestoneProgress(2, 1, new MilestoneView(TASK, "Beta", TODAY.AddDays(3), false, false)), 0, DefaultServerAnswers.POSTED, null, 0),
        new StatusUpdateSummary(1, StatusUpdateValue.OffTrack, "Week 12", MONA, DefaultServerAnswers.POSTED, false));

    private static RecentActivityItem Completed(long entryId) =>
        new(RecentActivityKind.TaskCompleted, entryId, BY_MONA, DefaultServerAnswers.POSTED, "Sketch the hero") { TaskId = TASK, ProjectName = "Website" };

    private static WidgetProjectRow Backlog() => new(DefaultServerAnswers.IDEAS, "Ideas", "Engineering",
        new ProjectHeadline(ProjectKind.Backlog, false, 5, 1, default, null, false, new BacklogHealth(4, new OldestOpenTask(12, TASK, "Old idea"), 1, 30)),
        new PortfolioProjectFacts(null, null, 0, null, null, 0), null);

    private static WidgetDeadline TaskDue(TaskRow task) => WidgetDeadline.OfTask(task, new WidgetDeadlineTask("Art", "Website", true));

    private void AnswerDeadlines()
    {
        WidgetDeadline[] coming =
        [
            TaskDue(new TaskRow(TASK, "Sketch the hero", WorkStatus.ToDo, 0, MONA, DueDate: TODAY)),
            TaskDue(new TaskRow(TASK + 1, "Beta", WorkStatus.ToDo, 0, DueDate: TODAY.AddDays(1), IsMilestone: true)),
            new(DeadlineKind.TargetFinish, DefaultServerAnswers.LAUNCH, "Launch", TODAY.AddDays(2), MONA, "Art"),
            new(DeadlineKind.GoalPeriodEnd, GOAL, "Grow signups", TODAY.AddDays(3), null, "Art"),
        ];
        WidgetDeadline[] past = [TaskDue(new TaskRow(TASK + 2, "Missed", WorkStatus.ToDo, 0, MONA, DueDate: TODAY.AddDays(-9)))];
        Server.Answer<IWidgetDeadlinesService, WidgetDeadlinesQuery, WidgetDeadlines>(service => service.GetAsync(default!, default),
            query => query.IsPast ? new WidgetDeadlines(true, past, 1, 2, 1) : new WidgetDeadlines(true, coming, 4, 1, 1));
    }

    /// <summary>The Home page with only the Widgets of <paramref name="kinds" />, each in a whole row.</summary>
    private IRenderedComponent<Home> ShowOnly(params WidgetKind[] kinds)
    {
        Server.Answer<IHomePageService, WidgetArrangement>(service => service.GetArrangementAsync(default), new WidgetArrangement(kinds.Select(kind => new WidgetPlace(kind, true)).ToList(), true));
        return Render<Home>();
    }
}
