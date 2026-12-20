using Bunit;
using Hasana.Application.Capacity;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Application.Workload;
using Hasana.Domain.Capacity;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class WorkloadScreenTests : LocalisedContextBase
{
    private const long ART = 1;

    private static readonly DateOnly WEEK = new(2026, 12, 6);

    private static readonly PersonSummary MONA = new(4, "Mona Al-Saud", "mona@alnoor.example");

    private readonly StubChangeFeed _feed = new();

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    public WorkloadScreenTests()
    {
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(_clock);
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
    [InlineData("en", "Task count", "Story points")]
    [InlineData("ar", "عدد المهام", "Story points")]
    public void The_measure_menu_offers_task_count_and_each_number_field_name_as_addresses(string code, string taskCount, string field)
    {
        UseLanguage(code);
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-measure").Click();

        page.WaitForAssertion(() => Assert.Equal([taskCount, field], page.FindAll("#workload-measures a").Select(option => option.TextContent.Trim())));
        Assert.Equal(taskCount, page.Find("#workload-measure").TextContent.Trim());
        Assert.Equal("page", page.Find("#workload-measure-0").GetAttribute("aria-current"));
        Assert.EndsWith("?field=Story%20points", page.Find("#workload-measure-1").GetAttribute("href"));
    }

    [Fact]
    public void A_failed_read_of_the_measures_leaves_the_menu_offering_the_known_ones()
    {
        UseLanguage("en");
        Answer(new WorkloadSetup(WeeklyCapacityMeasure.OfField("Story points"), null), new WorkloadWeek(WEEK, 1, 0, 0));
        Server.Fault<IWeeklyCapacityService, IReadOnlyList<WeeklyCapacityLine>>(service => service.GetDefaultsAsync(default), new InvalidOperationException("Down"));
        IRenderedComponent<WorkloadPage> page = RenderPage(field: "Story points");

        page.Find("#workload-measure").Click();

        page.WaitForAssertion(() => Assert.Equal(["Task count", "Story points"], page.FindAll("#workload-measures a").Select(option => option.TextContent.Trim())));
    }

    [Fact]
    public void A_read_of_the_measures_that_never_answers_is_given_up_and_leaves_the_known_ones()
    {
        UseLanguage("en");
        TaskCompletionSource<IReadOnlyList<WeeklyCapacityLine>> held = Server.Hold<IWeeklyCapacityService, IReadOnlyList<WeeklyCapacityLine>>(service => service.GetDefaultsAsync(default));
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-measure").Click();
        _clock.Advance(WorkloadMeasureMenu.READ_LIMIT);
        page.WaitForAssertion(() => Assert.Single(Server.CallsTo<IWeeklyCapacityService>(service => service.GetDefaultsAsync(default))));
        held.SetResult([new WeeklyCapacityLine(WeeklyCapacityMeasure.TASK_COUNT, 6, null), new WeeklyCapacityLine(WeeklyCapacityMeasure.OfField("Story points"), null, null)]);

        page.WaitForAssertion(() => Assert.Equal(["Task count"], page.FindAll("#workload-measures a").Select(option => option.TextContent.Trim())));
    }

    [Theory]
    [InlineData("en", "2 with no value")]
    [InlineData("ar", "بلا قيمة: 2")]
    public void A_field_with_no_capacity_shows_sums_with_no_capacity_line_and_the_tasks_with_no_value(string code, string unvalued)
    {
        UseLanguage(code);
        Answer(new WorkloadSetup(WeeklyCapacityMeasure.OfField("Story points"), null),
            new WorkloadWeek(WEEK, 7.5m, 0, 0, 2), new WorkloadWeek(WEEK.AddDays(7), 2.5m, 0, 0));

        IRenderedComponent<WorkloadPage> page = RenderPage(field: "Story points");

        Assert.Equal("Story points", page.Find("#workload-measure").TextContent.Trim());
        Assert.Empty(page.FindAll("#workload-member-1-4 .workload-capacity"));
        Assert.Equal("7.5", page.Find("#workload-cell-1-4-2026-12-06 .workload-count").TextContent);
        Assert.Equal(unvalued, page.Find("#workload-cell-1-4-2026-12-06 .workload-unvalued").TextContent);
        Assert.Empty(page.FindAll("#workload-cell-1-4-2026-12-13 .workload-unvalued"));
        Assert.Equal(["is-view 0% 33.33%"], Segments(page, "2026-12-13"));
        Assert.Empty(page.FindAll(".workload-load.is-over"));
        Assert.Empty(page.FindAll(".workload-legend .is-over"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_field_with_a_capacity_shows_it_under_the_name_and_in_each_week()
    {
        UseLanguage("en");
        Answer(new WorkloadSetup(WeeklyCapacityMeasure.OfField("Story points"), 12.5m), new WorkloadWeek(WEEK, 15, 0, 0));

        IRenderedComponent<WorkloadPage> page = RenderPage(field: "Story points");

        Assert.Equal("12.5 a week", page.Find("#workload-member-1-4 .workload-capacity").TextContent);
        Assert.Equal("15 / 12.5", page.Find("#workload-cell-1-4-2026-12-06 .workload-count").TextContent);
        Assert.Contains("is-over", page.Find("#workload-cell-1-4-2026-12-06 .workload-load").ClassList);
        Assert.Equal("Story points: 15 of 12.5. Work in this view: 15. Other work: 0. Private tasks: 0.", page.Find("#workload-cell-1-4-2026-12-06 svg").GetAttribute("aria-label"));
    }

    [Fact]
    public void The_address_field_is_asked_of_the_server()
    {
        UseLanguage("en");
        TeamWorkloadQuery? asked = null;
        Server.Answer<IWorkloadService, TeamWorkloadQuery, TeamWorkload>(service => service.GetTeamAsync(default!, default), query =>
        {
            asked = query;
            return Workload(new WorkloadSetup(WeeklyCapacityMeasure.OfField(query.FieldName), null), [new WorkloadWeek(WEEK, 1, 0, 0)]);
        });

        RenderPage(field: "Story points");

        Assert.Equal((WeeklyCapacityMeasureKind.NumberField, "Story points"), (asked!.Kind, asked.FieldName));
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

    private static IEnumerable<string> Segments(IRenderedComponent<WorkloadPage> page, string week) =>
        page.FindAll($"#workload-cell-1-4-{week} rect")
            .Select(rect => $"{rect.ClassList[^1]} {rect.GetAttribute("x")} {rect.GetAttribute("width")}");

    private IRenderedComponent<WorkloadPage> RenderPage(string? field = null)
    {
        if (field is not null)
        {
            NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
            navigation.NavigateTo(navigation.GetUriWithQueryParameter("field", field));
        }

        IRenderedComponent<WorkloadPage> page = Render<WorkloadPage>(parameters => parameters.Add(shown => shown.TeamId, ART));
        page.WaitForElement("#workload-member-1-4");
        return page;
    }

    private void Answer(params WorkloadWeek[] weeks) => Answer(new WorkloadSetup(WeeklyCapacityMeasure.TASK_COUNT, 6), weeks);

    private void Answer(WorkloadSetup setup, params WorkloadWeek[] weeks) =>
        Server.Answer<IWorkloadService, TeamWorkloadQuery, TeamWorkload>(service => service.GetTeamAsync(default!, default), _ => Workload(setup, weeks));

    private static TeamWorkload Workload(WorkloadSetup setup, IReadOnlyList<WorkloadWeek> weeks) =>
        new(ART, "Art", setup.Measure, weeks.Select(week => week.Start).ToList(), WEEK, [new WorkloadGroup(ART, "Art", [new WorkloadMember(MONA, setup.Capacity, weeks, [])])]);

    /// <summary>What a stubbed Workload is measured in and Mona's capacity in it.</summary>
    private sealed record WorkloadSetup(WeeklyCapacityMeasure Measure, decimal? Capacity);
}
