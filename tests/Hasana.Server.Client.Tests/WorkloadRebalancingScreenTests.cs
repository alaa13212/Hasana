using Bunit;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Workload;
using Hasana.Domain.Capacity;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Dates;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class WorkloadRebalancingScreenTests : LocalisedContextBase
{
    private const long ART = 1;
    private const long CHARACTERS = 2;
    private const long RIG = 11;

    private static readonly DateOnly WEEK = new(2026, 12, 6);

    private static readonly PersonSummary LINA = new(3, "Lina Al-Harbi", "lina@alnoor.example");
    private static readonly PersonSummary MONA = new(4, "Mona Al-Saud", "mona@alnoor.example");
    private static readonly PersonSummary SARA = new(5, "Sara Al-Noor", "sara@alnoor.example");

    private static readonly WorkloadTask[] TASKS =
    [
        new(RIG, "Rig", "Spring release", WEEK.AddDays(1), WEEK.AddDays(8), WorkloadTaskKind.InView),
        new(12, "Brochure", "Campaign", WEEK.AddDays(3), WEEK.AddDays(3), WorkloadTaskKind.Other),
        new(null, null, null, WEEK.AddDays(4), WEEK.AddDays(5), WorkloadTaskKind.Private),
    ];


    public WorkloadRebalancingScreenTests()
    {
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));
        Server.Answer<IWorkloadService, TeamWorkload>(service => service.GetTeamAsync(default!, default), Workload());
        Server.Answer<IWorkloadMoveService, WorkloadMoveResult>(service => service.MoveAsync(default!, default), new WorkloadMoveResult(Moved(), false));
        Server.Answer<IWorkloadMoveService, WorkloadMoveChoices>(service => service.GetChoicesAsync(default!, default), new WorkloadMoveChoices(null,
        [
            new WorkloadReassignChoice(new WorkloadSeat(ART, LINA.Id), false, Refusal.AssignmentNotAllowed),
            new WorkloadReassignChoice(new WorkloadSeat(ART, MONA.Id), false),
            new WorkloadReassignChoice(new WorkloadSeat(CHARACTERS, SARA.Id), true),
        ]));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void Dragging_a_bar_to_another_day_moves_it_by_the_days_between_and_offers_Undo(string code)
    {
        UseLanguage(code);
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        IReadOnlyList<DateUndoOffer> offers = OffersDuring(() =>
        {
            DragRig(page, 3);
            page.Find("#workload-tasks-1-4 .workload-day-drop[data-day='5']").Drop();
        });

        WorkloadMoveForm sent = Assert.Single(SentMoves());
        Assert.Equal((ART, RIG, 2, null), (sent.TeamId, sent.TaskId, sent.Days, sent.Seat));
        Assert.Equal("Rig", Assert.Single(offers).TaskName);
    }

    [Fact]
    public void Dropping_a_bar_on_another_members_week_reassigns_it_and_moves_it_by_whole_weeks()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        DragRig(page, 3);
        page.Find("#workload-cell-2-5-2026-12-13").Drop();

        WorkloadMoveForm sent = Assert.Single(SentMoves());
        Assert.Equal((7, new WorkloadSeat(CHARACTERS, SARA.Id)), (sent.Days, sent.Seat));
    }

    [Fact]
    public void Dropping_a_bar_on_another_members_name_reassigns_it_on_the_same_days_and_on_its_own_row_moves_nothing()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        DragRig(page, 2);
        page.Find("#workload-member-1-4").Drop();
        DragRig(page, 2);
        page.Find("#workload-member-1-3").Drop();

        WorkloadMoveForm sent = Assert.Single(SentMoves());
        Assert.Equal((0, new WorkloadSeat(ART, LINA.Id)), (sent.Days, sent.Seat));
    }

    [Fact]
    public void Only_work_in_the_view_can_be_dragged()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        Assert.Equal(["true", null, null], page.FindAll("#workload-tasks-1-4 .workload-task").Select(bar => bar.GetAttribute("draggable")));
    }

    [Theory]
    [InlineData("en", "Week of 6 Dec 2026", "Week earlier", "Week later", "Reassign", "Goes to the Intake of Characters as Suggested assignee", "Other work moves only from its own task.", "Only a lead or Dispatcher of the team, or of a team above it, can assign its tasks when it is lead-only. Otherwise its members can, but Guests and people outside it cannot unless they lead or dispatch for a team above it.")]
    [InlineData("ar", "أسبوع 6\u200F\u200F/12\u200F\u200F/2026", "تقديم أسبوع", "تأخير أسبوع", "إعادة الإسناد", "تذهب إلى طلبات فريق Characters مُسنَدًا إليه مقترحًا", "يُنقل العمل الآخر من مهمته فقط.", "عندما يقتصر الإسناد على القيادة، لا يسند مهام الفريق إلا قائده أو موزّعوه، أو قائد فريق أعلى منه أو موزّعوه. وفيما عدا ذلك يسندها أعضاؤه، أما الضيوف ومن هم خارجه فلا يسندون إلا إذا كانوا قادة أو موزّعين في فريق أعلى منه.")]
    public void Clicking_a_week_opens_a_pane_of_its_tasks_with_Reassign_greying_those_the_person_may_not_assign(
        string code, string week, string earlier, string later, string reassign, string throughIntake, string otherNote, string notAllowed)
    {
        UseLanguage(code);
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-cell-1-4-2026-12-06 .workload-cell-open").Click();
        page.WaitForElement("#week-earlier-11");
        page.Find("#reassign-11").Click();

        Assert.Equal(week, page.Find("#workload-week-pane header p").TextContent.Trim());
        Assert.Equal(3, page.FindAll("#workload-week-pane .workload-week-task").Count);
        Assert.Equal([earlier, later, reassign], page.FindAll("#workload-week-task-11 .btn").Select(button => button.TextContent.Trim()));
        Assert.Contains(otherNote, page.Find("#workload-week-task-12").TextContent);
        Assert.Empty(page.FindAll("#workload-week-task-12 .btn"));
        Assert.Empty(page.FindAll("#reassign-11-1-4"));
        Assert.True(page.Find("#reassign-11-1-3").HasAttribute("disabled"));
        Assert.Contains(notAllowed, page.Find("#reassign-11-1-3").TextContent);
        Assert.Contains(throughIntake, page.Find("#reassign-11-2-5").TextContent);
        Assert.Equal("1 / 6", page.Find("#reassign-11-2-5 .workload-seat-load").TextContent);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void The_pane_moves_a_task_a_week_and_reassigns_it_saying_when_it_went_to_an_Intake()
    {
        UseLanguage("en");
        Server.Answer<IWorkloadMoveService, WorkloadMoveResult>(service => service.MoveAsync(default!, default), new WorkloadMoveResult(new DateChangeResult(), true));
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-cell-1-4-2026-12-06 .workload-cell-open").Click();
        page.WaitForElement("#week-later-11");

        page.Find("#week-later-11").Click();
        page.Find("#reassign-11").Click();
        page.Find("#reassign-11-2-5").Click();

        Assert.Equal([(7, null), (0, new WorkloadSeat(CHARACTERS, SARA.Id))], SentMoves().Select(form => (form.Days, form.Seat)));
        Assert.Equal("Rig now waits in the Intake of Characters, with Sara Al-Noor as Suggested assignee.", page.Find("#workload-suggested").TextContent.Trim());
    }

    [Fact]
    public void Someone_who_may_not_move_the_dates_sees_why_beside_the_disabled_week_buttons()
    {
        UseLanguage("en");
        Server.Answer<IWorkloadMoveService, WorkloadMoveChoices>(service => service.GetChoicesAsync(default!, default), new WorkloadMoveChoices(Refusal.DueDateNotAllowed, []));
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-cell-1-4-2026-12-06 .workload-cell-open").Click();
        page.WaitForElement("#week-earlier-11");

        Assert.True(page.Find("#week-earlier-11").HasAttribute("disabled"));
        Assert.True(page.Find("#week-later-11").HasAttribute("disabled"));
        Assert.Equal("Only the assignee, or a lead or Dispatcher of the task's team, can change the Due date.", page.Find("#workload-week-task-11 [role=alert]").TextContent.Trim());
    }

    [Fact]
    public void A_refused_drop_says_why()
    {
        UseLanguage("en");
        Server.Refuse<IWorkloadMoveService, WorkloadMoveResult>(service => service.MoveAsync(default!, default), Refusal.AssignmentNotAllowed);
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        DragRig(page, 3);
        page.Find("#workload-member-2-5").Drop();

        page.WaitForAssertion(() => Assert.Equal("Only a lead or Dispatcher of the team, or of a team above it, can assign its tasks when it is lead-only. Otherwise its members can, but Guests and people outside it cannot unless they lead or dispatch for a team above it.", page.Find("[role=alert]").TextContent.Trim()));
    }

    private static DateChangeResult Moved() =>
        new() { UndoToken = Guid.NewGuid(), Due = new DateMove(WEEK.AddDays(8), WEEK.AddDays(10)), Start = new DateMove(WEEK.AddDays(1), WEEK.AddDays(3)) };

    private static TeamWorkload Workload()
    {
        WorkloadWeek[] weeks = [new(WEEK, 1, 1, 1), new(WEEK.AddDays(7), 1, 0, 0)];
        WorkloadWeek[] idle = [new(WEEK, 1, 0, 0), new(WEEK.AddDays(7), 0, 0, 0)];
        return new TeamWorkload(ART, "Art", WeeklyCapacityMeasure.TASK_COUNT, weeks.Select(week => week.Start).ToList(), WEEK,
            [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday],
            [
                new WorkloadGroup(ART, "Art", [new WorkloadMember(LINA, 6, idle, []), new WorkloadMember(MONA, 6, weeks, TASKS)]),
                new WorkloadGroup(CHARACTERS, "Characters", [new WorkloadMember(SARA, 6, idle, [])]),
            ]);
    }

    /// <summary>Starts dragging Rig on Mona's open row by the day it is held by.</summary>
    private static void DragRig(IRenderedComponent<WorkloadPage> page, int day)
    {
        page.Find($"#workload-tasks-1-4 .workload-task-days > i[data-day='{day}']").PointerDown();
        page.Find("#workload-tasks-1-4 .workload-task").DragStart();
    }

    private IReadOnlyList<WorkloadMoveForm> SentMoves() => Server.Sent<IWorkloadMoveService, WorkloadMoveForm>(service => service.MoveAsync(default!, default));

    private IRenderedComponent<WorkloadPage> RenderPage()
    {

        IRenderedComponent<WorkloadPage> page = Render<WorkloadPage>(parameters => parameters.Add(shown => shown.TeamId, ART));
        page.WaitForElement("#workload-member-1-4");
        return page;
    }

    /// <summary>The Undo offers made while <paramref name="act" /> runs.</summary>
    private List<DateUndoOffer> OffersDuring(Action act)
    {
        List<DateUndoOffer> offers = [];
        IDateUndoOffers source = Services.GetRequiredService<IDateUndoOffers>();
        source.Offered += Record;
        try
        {
            act();
        }
        finally
        {
            source.Offered -= Record;
        }

        return offers;

        void Record(object? sender, DateUndoOffer offer) => offers.Add(offer);
    }
}
