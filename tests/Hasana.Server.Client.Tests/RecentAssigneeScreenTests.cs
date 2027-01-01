using System.Globalization;
using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class RecentAssigneeScreenTests : LocalisedContextBase
{
    private const long MARKETING = 5;
    private const long RESEARCH = 6;

    private static readonly TimeSpan READ_LIMIT = TimeSpan.FromSeconds(5);

    private static readonly SignedInPerson ME = new(3, "Sara Adel", false, HasLetterShortcuts: true);
    private static readonly PersonSummary AYA = new(7, "Aya Nasser", "aya@alnoor.example");
    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");
    private static readonly PersonSummary SELF = new(3, "Sara Adel", "sara@alnoor.example");
    private static readonly PersonSummary BADR = new(9, "Badr Salem", "badr@alnoor.example");
    private static readonly PersonSummary DANA = new(10, "Dana Karim", "dana@alnoor.example");

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    /// <summary>The task is Design's, with Aya, Mona and the reader; Badr is in Marketing and Research, Dana in Research.</summary>
    public RecentAssigneeScreenTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DesignTask(null));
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
    [InlineData("en", "Needs a form")]
    [InlineData("ar", "يحتاج إلى نموذج")]
    public void A_team_that_requires_a_form_says_so_wherever_the_pickers_name_it(string code, string note)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default),
            [new TeamChoice(4, "Design", [AYA, MONA, SELF]), new TeamChoice(MARKETING, "Marketing", [BADR]), new TeamChoice(RESEARCH, "Research", [BADR, DANA]) { IsFormRequired = true }]);
        Answer(new RecentAssignee(BADR.Id, RESEARCH));

        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#task-assignee").Click();
        Assert.Equal(["Research"], pane.FindAll("#task-assignee-options .picker-group-note").Select(shown => shown.ParentElement!.QuerySelector("bdi")!.TextContent));
        Assert.Equal(note, pane.Find("#task-assignee-options .picker-group-note").TextContent);
        AngleSharp.Dom.IElement recent = pane.Find("#task-assignee-options .picker-item-note");
        Assert.Contains(BADR.Name, recent.ParentElement!.TextContent);
        AssertFitsAPhone(pane);

        pane.Find("#task-assignee").Click();
        pane.Find("#task-team").Click();
        AngleSharp.Dom.IElement team = pane.Find("#task-team-options .picker-item-note");
        Assert.Equal(note, team.TextContent);
        Assert.Contains("Research", team.ParentElement!.TextContent);
        Assert.Single(pane.FindAll("#task-team-options .picker-item-note"));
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

        Assert.Equal([string.Format(CultureInfo.CurrentCulture, Text("PersonYou"), ME.Name), $"[{Text("RecentAssignees")}]", MONA.Name, "[Design]", AYA.Name], Listed(pane, "accept-assignee"));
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
    public async Task A_late_answer_leaves_an_open_list_as_it_is_until_it_opens_again()
    {
        TaskCompletionSource<IReadOnlyList<RecentAssignee>> held = Server.Hold<ITaskService, IReadOnlyList<RecentAssignee>>(service => service.GetRecentAssigneesAsync(0, false, default));
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#task-assignee").Click();
        IReadOnlyList<string> before = Listed(pane, "task-assignee");

        int renders = pane.RenderCount;
        held.SetResult([new RecentAssignee(MONA.Id, 4)]);
        pane.WaitForState(() => pane.RenderCount > renders);
        Assert.Equal(before, Listed(pane, "task-assignee"));

        await pane.Find("#task-assignee").ClickAsync();
        await pane.Find("#task-assignee").ClickAsync();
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

    [Theory]
    [InlineData("task-assignee")]
    [InlineData("accept-assignee")]
    public void Each_opening_reads_the_recent_people_again_for_the_next_one(string id)
    {
        Answer(new RecentAssignee(MONA.Id, 4));
        IRenderedComponent<TaskPane> pane = ShowPane();
        AssertAyaShowsFromTheSecondOpening(pane, id);
    }

    [Fact]
    public async Task A_live_update_reads_nobody_again()
    {
        Answer(new RecentAssignee(MONA.Id, 4));
        IRenderedComponent<TaskPane> pane = ShowPane();
        Server.ClearCalls();

        await RaiseTaskChangedAsync(pane);

        Assert.NotEmpty(Server.CallsTo<ITaskService>(service => service.GetTaskAsync(0, default)));
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.GetRecentAssigneesAsync(0, false, default)));
    }

    [Theory]
    [InlineData("task-assignee")]
    [InlineData("accept-assignee")]
    public void Someone_just_assigned_in_the_pane_is_recent_the_next_time_the_picker_opens(string id)
    {
        Answer(new RecentAssignee(MONA.Id, 4));
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find($"#{id}").Click();
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DesignTask(AYA) with { Triage = new TriageRights(CanTriage: false, CanClaim: false) });
        Answer(new RecentAssignee(AYA.Id, 4), new RecentAssignee(MONA.Id, 4));

        pane.FindAll($"#{id}-options .picker-option").Single(option => option.TextContent.Contains(AYA.Name)).Click();
        if (id == "accept-assignee")
            pane.Find("#accept-task-form").Submit();

        pane.Find("#task-assignee").Click();
        Assert.Equal(AYA.Name, FirstRecent(pane, "task-assignee"));
    }

    [Fact]
    public async Task Someone_assigned_before_the_task_came_back_to_the_Intake_is_recent_in_the_Accept_dialog()
    {
        Answer(new RecentAssignee(MONA.Id, 4));
        IRenderedComponent<TaskPane> pane = ShowPane();
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DesignTask(AYA) with { Triage = new TriageRights(CanTriage: false, CanClaim: false) });
        Answer(new RecentAssignee(AYA.Id, 4), new RecentAssignee(MONA.Id, 4));
        pane.Find("#task-assignee").Click();
        pane.FindAll("#task-assignee-options .picker-option").Single(option => option.TextContent.Contains(AYA.Name)).Click();

        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DesignTask(null));
        await RaiseTaskChangedAsync(pane);

        pane.Find("#accept-assignee").Click();
        Assert.Equal(AYA.Name, FirstRecent(pane, "accept-assignee"));
    }

    [Theory]
    [InlineData("task-assignee")]
    [InlineData("accept-assignee")]
    public async Task A_failed_or_hanging_read_keeps_the_recent_people_held_and_the_next_opening_tries_again(string id)
    {
        Answer(new RecentAssignee(MONA.Id, 4));
        IRenderedComponent<TaskPane> pane = ShowPane();

        Server.Fault<ITaskService, IReadOnlyList<RecentAssignee>>(service => service.GetRecentAssigneesAsync(0, false, default), new InvalidOperationException("offline"));
        pane.Find($"#{id}").Click();
        pane.Find($"#{id}").Click();

        Server.Hold<ITaskService, IReadOnlyList<RecentAssignee>>(service => service.GetRecentAssigneesAsync(0, false, default));
        pane.Find($"#{id}").Click();
        Assert.Equal(MONA.Name, FirstRecent(pane, id));
        await pane.InvokeAsync(() => _clock.Advance(READ_LIMIT));
        pane.Find($"#{id}").Click();

        AssertAyaShowsFromTheSecondOpening(pane, id);
    }

    [Fact]
    public void Picking_a_recent_person_in_the_Accept_dialog_accepts_the_task_for_them()
    {
        Answer(new RecentAssignee(MONA.Id, 4));
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#accept-assignee").Click();

        pane.FindAll("#accept-assignee-options .picker-option").Single(option => option.TextContent.Contains(MONA.Name)).Click();
        pane.Find("#accept-task-form").Submit();

        Assert.Equal(MONA.Id, Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default))).PersonId);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Names_and_team_notes_are_cut_in_their_own_direction(string code)
    {
        UseLanguage(code);
        Answer(new RecentAssignee(BADR.Id, RESEARCH));
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#task-assignee").Click();

        AngleSharp.Dom.IElement badr = pane.FindAll("#task-assignee-options .picker-option").First(option => option.TextContent.Contains(BADR.Name));
        Assert.Equal((BADR.Name, "auto"), (badr.QuerySelector(".truncate")!.TextContent, badr.QuerySelector(".truncate")!.GetAttribute("dir")));
        Assert.Equal(("Research", "auto"), (badr.QuerySelector(".picker-option-note")!.TextContent, badr.QuerySelector(".picker-option-note")!.GetAttribute("dir")));
        Assert.Equal("auto", pane.Find("#task-assignee > .property-words").GetAttribute("dir"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void You_follows_the_readers_name_in_the_direction_of_the_interface(string code)
    {
        UseLanguage(code);
        foreach (string name in new[] { "Sara Adel", "سارة عادل" })
        {
            PersonSummary reader = SELF with { Name = name };
            Server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), [AYA, MONA, reader]);
            Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DesignTask(reader));
            IRenderedComponent<TaskPane> pane = ShowPane();
            pane.Find("#task-assignee").Click();

            AssertYouStandsOutsideTheName(pane.Find("#task-assignee > .property-words"), name);
            AssertYouStandsOutsideTheName(pane.Find("#task-assignee-options .picker-option.is-current > .truncate"), name);
        }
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

    private static TaskDetail DesignTask(PersonSummary? assignee) =>
        DefaultServerAnswers.SETUP_TASK_DETAIL with { CanAssign = true, Assignee = assignee, AssigneeTeam = new AssigneeTeam(4, "Design"), RequestedDate = new DateOnly(2026, 12, 20), Triage = new TriageRights(CanTriage: true, CanClaim: false) };

    /// <summary>The words of the picker's open list in order, headings in brackets, without open task counts.</summary>
    private static IReadOnlyList<string> Listed(IRenderedComponent<TaskPane> pane, string id) =>
        pane.FindAll($"#{id}-options > li").Select(line => line.ClassList.Contains("picker-group")
            ? $"[{line.TextContent.Trim()}]"
            : string.Join(' ', line.QuerySelectorAll(".picker-option > .truncate, .picker-option-note").Select(words => words.TextContent.Trim()))).ToList();

    /// <summary>Checks that only <paramref name="name" /> takes its own direction, and that "(you)" comes after it.</summary>
    private void AssertYouStandsOutsideTheName(AngleSharp.Dom.IElement words, string name)
    {
        AngleSharp.Dom.IElement isolated = Assert.Single(words.Children);
        Assert.Equal((name, "auto"), (isolated.TextContent, isolated.GetAttribute("dir")));
        Assert.False(words.HasAttribute("dir"));
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, Text("PersonYou"), name), words.TextContent);
    }

    /// <summary>Tells the pane that its task changed, as another person's change does.</summary>
    private Task RaiseTaskChangedAsync(IRenderedComponent<TaskPane> pane) =>
        pane.InvokeAsync(() => ((StubChangeFeed)Services.GetRequiredService<IChangeFeed>()).RaiseAsync(new LiveItem(LiveItemKind.Task, DefaultServerAnswers.SETUP_TASK)));

    /// <summary>The first line under the heading of the recent people in the picker's open list.</summary>
    private string FirstRecent(IRenderedComponent<TaskPane> pane, string id) =>
        Listed(pane, id).SkipWhile(line => line != $"[{Text("RecentAssignees")}]").Skip(1).First();

    /// <summary>Assigns Aya elsewhere, then opens the picker twice: first with Mona still on top, then with Aya.</summary>
    private void AssertAyaShowsFromTheSecondOpening(IRenderedComponent<TaskPane> pane, string id)
    {
        Answer(new RecentAssignee(AYA.Id, 4));
        pane.Find($"#{id}").Click();
        Assert.Equal(MONA.Name, FirstRecent(pane, id));

        pane.Find($"#{id}").Click();
        pane.Find($"#{id}").Click();
        Assert.Equal(AYA.Name, FirstRecent(pane, id));
    }

    private void Answer(params RecentAssignee[] recent) =>
        Server.Answer<ITaskService, IReadOnlyList<RecentAssignee>>(service => service.GetRecentAssigneesAsync(0, false, default), recent);

    private IRenderedComponent<TaskPane> ShowPane() =>
        WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, DefaultServerAnswers.SETUP_TASK).AddCascadingValue(ME)));

    private string Text(string key) => Services.GetRequiredService<IStringLocalizer<Strings>>()[key];
}
