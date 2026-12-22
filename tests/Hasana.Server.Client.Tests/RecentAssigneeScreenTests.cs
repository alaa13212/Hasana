using System.Globalization;
using Bunit;
using Hasana.Application.People;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Tests;

public sealed class RecentAssigneeScreenTests : LocalisedContextBase
{
    private const long MARKETING = 5;
    private const long RESEARCH = 6;

    private static readonly SignedInPerson ME = new(3, "Sara Adel", false);
    private static readonly PersonSummary AYA = new(7, "Aya Nasser", "aya@alnoor.example");
    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");
    private static readonly PersonSummary SELF = new(3, "Sara Adel", "sara@alnoor.example");
    private static readonly PersonSummary BADR = new(9, "Badr Salem", "badr@alnoor.example");
    private static readonly PersonSummary DANA = new(10, "Dana Karim", "dana@alnoor.example");

    /// <summary>The task is Design's, with Aya, Mona and the reader; Badr is in Marketing and Research, Dana in Research.</summary>
    public RecentAssigneeScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { CanAssign = true, Assignee = null, AssigneeTeam = new AssigneeTeam(4, "Design"), Triage = new TriageRights(CanTriage: true, CanClaim: false) });
        Server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), [AYA, MONA, SELF]);
        Server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default),
            [new TeamChoice(4, "Design", [AYA, MONA, SELF]), new TeamChoice(MARKETING, "Marketing", [BADR]), new TeamChoice(RESEARCH, "Research", [BADR, DANA])]);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Task_pane_lists_recent_people_below_the_reader_and_above_the_teams_each_once(string code)
    {
        UseLanguage(code);
        Answer(new RecentAssignee(BADR.Id, RESEARCH), new RecentAssignee(MONA.Id, 4));
        string recent = Text("RecentAssignees");

        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#task-assignee").Click();

        Assert.Equal(
            [Text("Unassigned"), string.Format(CultureInfo.CurrentCulture, Text("PersonYou"), ME.Name), $"[{recent}]", $"{BADR.Name} Research", MONA.Name, "[Design]", AYA.Name, "[Research]", DANA.Name],
            Listed(pane, "task-assignee"));
        AssertFitsAPhone(pane);

        pane.FindAll("#task-assignee-options .picker-option").First(option => option.TextContent.Contains(BADR.Name)).Click();

        AssignTaskForm sent = Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        Assert.Equal((BADR.Id, (long?)RESEARCH), (sent.PersonId!.Value, sent.TeamId));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void In_a_task_without_a_team_the_other_people_stand_under_the_owning_team_not_with_the_recent_ones(string code)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL);
        Answer(new RecentAssignee(MONA.Id, 4));

        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#task-assignee").Click();

        Assert.Equal([$"[{Text("RecentAssignees")}]", MONA.Name, $"[{Text("OwningTeam")}]", AYA.Name], Listed(pane, "task-assignee").Skip(2).Take(4));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Accept_dialog_uses_the_same_order_and_asks_only_for_people_of_the_team(string code)
    {
        UseLanguage(code);
        Answer(new RecentAssignee(MONA.Id, 4));

        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#accept-assignee").Click();

        Assert.Equal([ME.Name, $"[{Text("RecentAssignees")}]", MONA.Name, "[Design]", AYA.Name], Listed(pane, "accept-assignee"));
        Assert.Contains(true, Server.Sent<ITaskService, bool>(service => service.GetRecentAssigneesAsync(0, false, default), 1));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Nobody_recent_shows_no_group(string code)
    {
        UseLanguage(code);

        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#task-assignee").Click();

        Assert.DoesNotContain($"[{Text("RecentAssignees")}]", Listed(pane, "task-assignee"));
        Assert.Equal(["[Design]", "[Marketing]", "[Research]"], Listed(pane, "task-assignee").Where(line => line.StartsWith('[')));
    }

    [Fact]
    public void Search_covers_everyone_under_every_team_of_theirs()
    {
        Answer(new RecentAssignee(BADR.Id, RESEARCH));
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#task-assignee").Click();

        pane.Find("#task-assignee-search").Input("badr");
        Assert.Equal(["[Marketing]", BADR.Name, "[Research]", BADR.Name], Listed(pane, "task-assignee"));

        pane.Find("#task-assignee-search").Input("research");
        Assert.Equal(["[Research]", BADR.Name, DANA.Name], Listed(pane, "task-assignee"));
    }

    [Fact]
    public void Recent_people_show_their_open_tasks()
    {
        Answer(new RecentAssignee(MONA.Id, 4));
        Server.Answer<ITaskService, AssigneeLoads>(service => service.GetAssigneeLoadsAsync(0, default), new AssigneeLoads(6, new Dictionary<long, int> { [MONA.Id] = 2 }));

        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#task-assignee").Click();

        pane.WaitForAssertion(() => Assert.Contains("2/6", pane.FindAll("#task-assignee-options .picker-option").Single(option => option.TextContent.Contains(MONA.Name)).TextContent));
    }

    [Fact]
    public void A_late_answer_leaves_an_open_list_as_it_is_until_it_opens_again()
    {
        TaskCompletionSource<IReadOnlyList<RecentAssignee>> held = Server.Hold<ITaskService, IReadOnlyList<RecentAssignee>>(service => service.GetRecentAssigneesAsync(0, false, default));
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#task-assignee").Click();
        IReadOnlyList<string> before = Listed(pane, "task-assignee");

        int renders = pane.RenderCount;
        held.SetResult([new RecentAssignee(MONA.Id, 4)]);
        pane.WaitForState(() => pane.RenderCount > renders);
        Assert.Equal(before, Listed(pane, "task-assignee"));

        pane.Find("#task-assignee").Click();
        pane.Find("#task-assignee").Click();
        Assert.Contains($"[{Text("RecentAssignees")}]", Listed(pane, "task-assignee"));
    }

    [Fact]
    public void A_failing_read_leaves_the_picker_without_the_group()
    {
        Server.Fault<ITaskService, IReadOnlyList<RecentAssignee>>(service => service.GetRecentAssigneesAsync(0, false, default), new InvalidOperationException("offline"));

        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#task-assignee").Click();

        Assert.Contains(MONA.Name, Listed(pane, "task-assignee"));
        Assert.Empty(pane.FindAll("#task-pane [role=alert]"));
    }

    [Fact]
    public void Enter_picks_the_first_match_of_a_search_not_the_first_recent_person()
    {
        Answer(new RecentAssignee(MONA.Id, 4));
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#task-assignee").Click();
        pane.Find("#task-assignee-search").Input("dana");
        pane.Find("#task-assignee-search").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal(DANA.Id, Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default))).PersonId);
    }

    /// <summary>The words of the picker's open list in order, headings in brackets, without open task counts.</summary>
    private static IReadOnlyList<string> Listed(IRenderedComponent<TaskPane> pane, string id) =>
        pane.FindAll($"#{id}-options > li").Select(line => line.ClassList.Contains("picker-group")
            ? $"[{line.TextContent.Trim()}]"
            : string.Join(' ', line.QuerySelectorAll(".picker-option > .truncate, .picker-option-note").Select(words => words.TextContent.Trim()))).ToList();

    private void Answer(params RecentAssignee[] recent) =>
        Server.Answer<ITaskService, IReadOnlyList<RecentAssignee>>(service => service.GetRecentAssigneesAsync(0, false, default), recent);

    private IRenderedComponent<TaskPane> ShowPane() =>
        WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, DefaultServerAnswers.SETUP_TASK).AddCascadingValue(ME)));

    private string Text(string key) => Services.GetRequiredService<IStringLocalizer<Strings>>()[key];
}
