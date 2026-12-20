using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Application.Workload;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class WorkloadScreenTests : LocalisedContextBase
{
    private const long ART = 1;

    private static readonly DateOnly WEEK = new(2026, 12, 6);

    private static readonly DayOfWeek[] SUNDAY_TO_THURSDAY = [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday];

    private static readonly PersonSummary MONA = new(4, "Mona Al-Saud", "mona@alnoor.example");

    private static readonly WorkloadTask[] TASKS =
    [
        new(10, "Sketch the hero", "Spring release", WEEK.AddDays(-5), WEEK.AddDays(2), WorkloadTaskKind.InView),
        new(11, "Rig", "Spring release", WEEK.AddDays(1), WEEK.AddDays(8), WorkloadTaskKind.InView),
        new(12, "Brochure", "Campaign", WEEK.AddDays(3), WEEK.AddDays(3), WorkloadTaskKind.Other),
        new(null, null, null, WEEK.AddDays(4), WEEK.AddDays(40), WorkloadTaskKind.Private),
    ];

    private readonly StubChangeFeed _feed = new();
    private readonly StubBrowserStorage _storage = new();

    public WorkloadScreenTests()
    {
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IBrowserStorage>(_storage);
        Answer(new WorkloadWeek(WEEK, 4, 2, 1), new WorkloadWeek(WEEK.AddDays(7), 1, 0, 0), new WorkloadWeek(WEEK.AddDays(14), 0, 0, 0));
    }

    [Theory]
    [InlineData("en", "Workload of Art", "6 a week", "Work in this view", "Other work", "Private tasks", "Over capacity")]
    [InlineData("ar", "عبء عمل Art", "السعة: 6 في الأسبوع", "عمل هذا العرض", "عمل آخر", "مهام خاصة", "تجاوز السعة")]
    public void The_grid_shows_each_member_by_week_with_their_capacity_and_a_legend(string code, string title, string capacity, string view, string other, string hidden, string over)
    {
        UseLanguage(code);

        IRenderedComponent<WorkloadPage> page = RenderPage();

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal("Art", page.Find("#workload-team-1 h2").TextContent.Trim());
        Assert.Equal("Mona Al-Saud", page.Find("#workload-member-1-4 .workload-person").TextContent.Trim());
        Assert.Equal(capacity, page.Find("#workload-member-1-4 .workload-capacity").TextContent);
        Assert.Equal([view, other, hidden, over], page.FindAll(".workload-legend > span").Select(item => item.TextContent.Trim()));
        Assert.Equal("7 / 6", page.Find("#workload-cell-1-4-2026-12-06 .workload-count").TextContent);
        Assert.Empty(page.FindAll("#workload-cell-1-4-2026-12-20 .workload-count"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "ltr")]
    [InlineData("ar", "rtl")]
    public void Weeks_run_left_to_right_and_names_and_bars_follow_the_page(string code, string direction)
    {
        UseLanguage(code);

        IRenderedComponent<WorkloadPage> page = RenderPage();

        Assert.Equal("ltr", page.Find(".workload-scroll").GetAttribute("dir"));
        Assert.Equal(direction, page.Find("#workload-member-1-4 .workload-who").GetAttribute("dir"));
        Assert.Equal(direction, page.Find("#workload-cell-1-4-2026-12-06 .workload-load").GetAttribute("dir"));
    }

    [Fact]
    public void Work_past_the_capacity_is_drawn_apart_and_the_week_is_marked_over_with_no_block()
    {
        UseLanguage("en");

        IRenderedComponent<WorkloadPage> page = RenderPage();

        Assert.Equal(["is-view 0% 57.14%", "is-other 57.14% 28.57%", "is-over 85.71% 14.29%"], Segments(page, "2026-12-06"));
        Assert.Equal(["is-view 0% 16.67%"], Segments(page, "2026-12-13"));
        Assert.Contains("is-over", page.Find("#workload-cell-1-4-2026-12-06 .workload-load").ClassList);
        Assert.DoesNotContain("is-over", page.Find("#workload-cell-1-4-2026-12-13 .workload-load").ClassList);
        Assert.Empty(page.FindAll("[role=alert]"));
    }

    [Fact]
    public void The_arrows_move_the_weeks_by_one_and_the_address_names_the_first()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        page.Find("#workload-next").Click();
        string next = navigation.Uri;
        page.Find("#workload-previous").Click();

        Assert.EndsWith("week=2026-12-13", next);
        Assert.EndsWith("week=2026-11-29", navigation.Uri);
    }

    [Fact]
    public async Task A_live_update_reads_the_Workload_again()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();
        Answer(new WorkloadWeek(WEEK, 2, 0, 0));

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Workload, ART)));

        page.WaitForAssertion(() => Assert.Equal("2 / 6", page.Find("#workload-cell-1-4-2026-12-06 .workload-count").TextContent));
    }

    [Theory]
    [InlineData("en", "Only members of the team or a team above it, and workspace admins, can open its workload.")]
    [InlineData("ar", "يستطيع أعضاء الفريق أو فريق أعلى منه ومديرو مساحة العمل فقط فتح عبء عمله.")]
    public void Someone_who_may_not_open_it_is_told_why(string code, string message)
    {
        UseLanguage(code);
        Server.Refuse<IWorkloadService>(service => service.GetTeamAsync(default!, default), Refusal.WorkloadNotAllowed);

        IRenderedComponent<WorkloadPage> page = Render<WorkloadPage>(parameters => parameters.Add(shown => shown.TeamId, ART));

        page.WaitForAssertion(() => Assert.Equal(message, page.Find("[role=alert]").TextContent.Trim()));
    }

    [Fact]
    public void The_team_page_links_to_the_Workload_only_for_those_who_may_open_it()
    {
        UseLanguage("en");
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(team => new TeamRights(TeamRole.Member, team.Id == ART ? TeamRight.SeeWorkload : TeamRight.None)));

        IRenderedComponent<TeamPage> seen = Render<TeamPage>(parameters => parameters.Add(team => team.TeamId, ART));
        IRenderedComponent<TeamPage> unseen = Render<TeamPage>(parameters => parameters.Add(team => team.TeamId, DefaultServerAnswers.CHARACTERS));

        seen.WaitForAssertion(() => Assert.Equal("/teams/1/workload", seen.Find("#team-workload").GetAttribute("href")));
        unseen.WaitForAssertion(() => Assert.Empty(unseen.FindAll("#team-workload")));
    }

    [Theory]
    [InlineData("en", "Spring release", "Campaign", "Private task")]
    [InlineData("ar", "Spring release", "Campaign", "مهمة خاصة")]
    public void Clicking_a_person_opens_their_row_with_task_bars_on_the_days_they_span_stacked_when_they_overlap(string code, string project, string other, string hidden)
    {
        UseLanguage(code);
        IRenderedComponent<WorkloadPage> page = RenderPage();
        Assert.Empty(page.FindAll("#workload-tasks-1-4"));

        page.Find("#workload-toggle-1-4").Click();

        Assert.Equal("true", page.Find("#workload-toggle-1-4").GetAttribute("aria-expanded"));
        Assert.Equal("ltr", page.Find("#workload-tasks-1-4").Closest(".workload-scroll")!.GetAttribute("dir"));
        Assert.Equal(
        [
            "is-view --from: 1; --to: 4; --row: 1|Sketch the hero|Sketch the hero · " + project,
            "is-view --from: 2; --to: 10; --row: 2|Rig|Rig · " + project,
            "is-other --from: 4; --to: 5; --row: 1|Brochure · Campaign|Brochure · " + other,
            "is-private --from: 5; --to: 22; --row: 1|" + hidden + "|" + hidden,
        ], page.FindAll("#workload-tasks-1-4 .workload-task").Select(bar =>
            $"{bar.ClassList[^1]} {bar.GetAttribute("style")}|{string.Join(' ', bar.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))}|{bar.GetAttribute("title")}"));
        Assert.All(page.FindAll("#workload-tasks-1-4 .workload-task [dir]"), name => Assert.Equal("auto", name.GetAttribute("dir")));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void The_days_outside_the_work_week_are_shaded_through_every_row()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-toggle-1-4").Click();

        Assert.Equal(["6 2", "7 2", "13 2", "14 2", "20 2", "21 2"], page.FindAll("#workload-tasks-1-4 .workload-day-off").Select(day =>
            string.Join(' ', day.GetAttribute("style")!.Split(';').Select(part => part.Split(':')[1].Trim()))));
    }

    [Fact]
    public void Tapping_a_bar_shows_its_whole_name_and_tapping_again_cuts_it()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        page.Find("#workload-tasks-1-4 .workload-task").Click();
        bool isShown = page.Find("#workload-tasks-1-4 .workload-task").ClassList.Contains("is-shown");
        page.Find("#workload-tasks-1-4 .workload-task").Click();

        Assert.True(isShown);
        Assert.DoesNotContain("is-shown", page.Find("#workload-tasks-1-4 .workload-task").ClassList);
    }

    [Fact]
    public void A_row_with_no_tasks_in_the_weeks_shown_says_so()
    {
        UseLanguage("en");
        Answer(TASKS.Select(task => task with { StartDate = WEEK.AddDays(60), DueDate = WEEK.AddDays(61) }).ToArray(), new WorkloadWeek(WEEK, 0, 0, 0));
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-toggle-1-4").Click();

        Assert.Empty(page.FindAll("#workload-tasks-1-4 .workload-task"));
        Assert.Equal("No tasks in these weeks", page.Find("#workload-tasks-1-4 .workload-empty").TextContent.Trim());
    }

    [Fact]
    public void Rows_start_as_the_viewer_last_left_them()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> first = RenderPage();
        first.Find("#workload-toggle-1-4").Click();
        IRenderedComponent<WorkloadPage> opened = RenderPage();
        opened.WaitForElement("#workload-tasks-1-4");
        opened.Find("#workload-toggle-1-4").Click();

        IRenderedComponent<WorkloadPage> closed = RenderPage();

        Assert.Empty(opened.FindAll("#workload-tasks-1-4"));
        Assert.Empty(closed.FindAll("#workload-tasks-1-4"));
    }

    private static IEnumerable<string> Segments(IRenderedComponent<WorkloadPage> page, string week) =>
        page.FindAll($"#workload-cell-1-4-{week} rect")
            .Select(rect => $"{rect.ClassList[^1]} {rect.GetAttribute("x")} {rect.GetAttribute("width")}");

    private IRenderedComponent<WorkloadPage> RenderPage()
    {
        IRenderedComponent<WorkloadPage> page = Render<WorkloadPage>(parameters => parameters.Add(shown => shown.TeamId, ART));
        page.WaitForElement("#workload-member-1-4");
        return page;
    }

    private void Answer(params WorkloadWeek[] weeks) => Answer(TASKS, weeks);

    private void Answer(IReadOnlyList<WorkloadTask> tasks, params WorkloadWeek[] weeks) =>
        Server.Answer<IWorkloadService, TeamWorkloadQuery, TeamWorkload>(service => service.GetTeamAsync(default!, default),
            _ => new TeamWorkload(ART, "Art", weeks.Select(week => week.Start).ToList(), WEEK, SUNDAY_TO_THURSDAY,
                [new WorkloadGroup(ART, "Art", [new WorkloadMember(MONA, 6, weeks, tasks)])]));
}
