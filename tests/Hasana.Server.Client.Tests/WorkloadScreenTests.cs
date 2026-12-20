using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Application.Workload;
using Hasana.Domain.Teams;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class WorkloadScreenTests : LocalisedContextBase
{
    private const long ART = 1;

    private static readonly DateOnly WEEK = new(2026, 12, 6);

    private static readonly PersonSummary MONA = new(4, "Mona Al-Saud", "mona@alnoor.example");

    private readonly StubChangeFeed _feed = new();

    public WorkloadScreenTests()
    {
        Services.AddSingleton<IChangeFeed>(_feed);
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

    private static IEnumerable<string> Segments(IRenderedComponent<WorkloadPage> page, string week) =>
        page.FindAll($"#workload-cell-1-4-{week} rect")
            .Select(rect => $"{rect.ClassList[^1]} {rect.GetAttribute("x")} {rect.GetAttribute("width")}");

    private IRenderedComponent<WorkloadPage> RenderPage()
    {
        IRenderedComponent<WorkloadPage> page = Render<WorkloadPage>(parameters => parameters.Add(shown => shown.TeamId, ART));
        page.WaitForElement("#workload-member-1-4");
        return page;
    }

    private void Answer(params WorkloadWeek[] weeks) =>
        Server.Answer<IWorkloadService, TeamWorkloadQuery, TeamWorkload>(service => service.GetTeamAsync(default!, default),
            _ => new TeamWorkload(ART, "Art", weeks.Select(week => week.Start).ToList(), WEEK,
                [new WorkloadGroup(ART, "Art", [new WorkloadMember(MONA, 6, weeks, [])])]));
}
