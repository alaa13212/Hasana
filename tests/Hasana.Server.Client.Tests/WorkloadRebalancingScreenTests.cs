using Bunit;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Application.Workload;
using Hasana.Domain.Capacity;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Undo;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class WorkloadRebalancingScreenTests : LocalisedContextBase
{
    private const long ART = 1;
    private const long CHARACTERS = 2;
    private const long RIG = 11;
    private const long POSTER = 21;
    private const long PROGRAMME = 30;

    private const string MONAS_ROW = "1-4";

    private static readonly DateOnly WEEK = new(2026, 12, 6);

    private static readonly PersonSummary LINA = new(3, "Lina Al-Harbi", "lina@alnoor.example");
    private static readonly PersonSummary MONA = new(4, "Mona Al-Saud", "mona@alnoor.example");
    private static readonly PersonSummary SARA = new(5, "Sara Al-Noor", "sara@alnoor.example");
    private static readonly PersonSummary HALA = new(6, "Hala Al-Qahtani", "hala@alnoor.example");

    private static readonly WorkloadTask[] TASKS =
    [
        new(RIG, "Rig", "Spring release", WEEK.AddDays(1), WEEK.AddDays(8), WorkloadTaskKind.InView),
        new(12, "Brochure", "Campaign", WEEK.AddDays(3), WEEK.AddDays(3), WorkloadTaskKind.Other),
        new(null, null, null, WEEK.AddDays(4), WEEK.AddDays(5), WorkloadTaskKind.Private),
    ];

    private static readonly WorkloadTask INK = new(13, "Ink", "Spring release", WEEK.AddDays(2), WEEK.AddDays(3), WorkloadTaskKind.InView);

    private readonly StubBrowserDragging _dragging = new();
    private readonly StubBrowserDocument _document = new();
    private readonly StubChangeFeed _feed = new();

    public WorkloadRebalancingScreenTests()
    {
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IBrowserDocument>(_document);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), new OrganisationSettings());
        Server.Answer<ITaskUndoService>(service => service.CloseAsync(default, default));
        Server.Answer<ITaskUndoService>(service => service.UndoAsync(default, default));
        Server.Answer<IWorkloadService, WorkloadDetail>(service => service.GetAsync(default!, default), Workload());
        Server.Answer<IWorkloadMoveService, WorkloadMoveResult>(service => service.MoveAsync(default!, default), new WorkloadMoveResult(Moved(), false));
        Server.Answer<IWorkloadMoveService, WorkloadMoveChoices>(service => service.GetChoicesAsync(default!, default), new WorkloadMoveChoices(null,
        [
            new WorkloadReassignChoice(new WorkloadSeat(ART, LINA.Id), LINA, false, null),
            new WorkloadReassignChoice(new WorkloadSeat(ART, MONA.Id), MONA, false, null),
            new WorkloadReassignChoice(new WorkloadSeat(ART, HALA.Id), HALA, false, Refusal.AssignmentNotAllowed),
            new WorkloadReassignChoice(new WorkloadSeat(CHARACTERS, SARA.Id), SARA, true, null),
        ]));
    }

    [Fact]
    public void A_team_with_no_one_to_reassign_to_shows_no_heading_in_the_Reassign_list()
    {
        UseLanguage("en");
        Server.Answer<IWorkloadMoveService, WorkloadMoveChoices>(service => service.GetChoicesAsync(default!, default),
            new WorkloadMoveChoices(null, [new WorkloadReassignChoice(new WorkloadSeat(ART, MONA.Id), MONA, false, null), new WorkloadReassignChoice(new WorkloadSeat(CHARACTERS, SARA.Id), SARA, false, null)]));
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-cell-1-4-2026-12-06 .workload-cell-open").Click();
        page.WaitForElement("#reassign-11");
        page.Find("#reassign-11").Click();

        Assert.Equal(["Characters"], page.FindAll("#reassign-list-11 .workload-seats-team").Select(team => team.TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "Nobody else in this view can take this task.")]
    [InlineData("ar", "لا يوجد شخص آخر في هذا العرض يمكنه تولي هذه المهمة.")]
    public void Reassign_says_why_it_is_off_when_nobody_else_can_take_the_task(string code, string reason)
    {
        UseLanguage(code);
        TaskCompletionSource<WorkloadMoveChoices> choices = Server.Hold<IWorkloadMoveService, WorkloadMoveChoices>(service => service.GetChoicesAsync(default!, default));
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-cell-1-4-2026-12-06 .workload-cell-open").Click();
        page.Find("#reassign-11").Click();

        choices.SetResult(new WorkloadMoveChoices(null, [new WorkloadReassignChoice(new WorkloadSeat(ART, MONA.Id), MONA, false, null)]));

        page.WaitForAssertion(() => Assert.Equal("true", page.Find("#reassign-11").GetAttribute("aria-disabled")));
        page.Find("#reassign-11").Click();
        AngleSharp.Dom.IElement button = page.Find("#reassign-11");
        Assert.False(button.HasAttribute("disabled"));
        Assert.False(button.HasAttribute("aria-expanded"));
        Assert.Equal((reason, reason), (button.GetAttribute("title"), button.GetAttribute("aria-description")));
        Assert.Equal(reason, page.Find($"#{button.GetAttribute("popovertarget")}").TextContent);
        Assert.Empty(page.FindAll("#reassign-list-11"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Pressing_a_Reassign_that_is_off_leaves_the_open_list_of_another_task_open()
    {
        UseLanguage("en");
        Server.Answer<IWorkloadService, WorkloadDetail>(service => service.GetAsync(default!, default), WithMonasTasks([.. TASKS, INK]));
        Server.Answer<IWorkloadMoveService, WorkloadTaskQuery, WorkloadMoveChoices>(service => service.GetChoicesAsync(default!, default), query => ChoicesOf(query.TaskId == RIG ? [LINA, MONA] : [MONA]));
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-cell-1-4-2026-12-06 .workload-cell-open").Click();
        page.WaitForAssertion(() => Assert.Equal("true", page.Find("#reassign-13").GetAttribute("aria-disabled")));
        page.Find("#reassign-11").Click();

        page.Find("#reassign-13").Click();

        Assert.NotEmpty(page.FindAll("#reassign-list-11"));
        Assert.Equal("true", page.Find("#reassign-11").GetAttribute("aria-expanded"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_Reassign_pressed_while_it_was_off_or_not_yet_known_to_be_opens_no_list_by_itself_once_somebody_can_take_the_task(bool isPressedBeforeKnown)
    {
        UseLanguage("en");
        TaskCompletionSource<WorkloadMoveChoices> choices = Server.Hold<IWorkloadMoveService, WorkloadMoveChoices>(service => service.GetChoicesAsync(default!, default));
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-cell-1-4-2026-12-06 .workload-cell-open").Click();
        if (isPressedBeforeKnown)
            page.Find("#reassign-11").Click();
        choices.SetResult(ChoicesOf([MONA]));
        page.WaitForAssertion(() => Assert.Equal("true", page.Find("#reassign-11").GetAttribute("aria-disabled")));
        if (!isPressedBeforeKnown)
            page.Find("#reassign-11").Click();
        Server.Answer<IWorkloadService, WorkloadDetail>(service => service.GetAsync(default!, default), WithMonasTasks([.. TASKS, INK]));
        Server.Answer<IWorkloadMoveService, WorkloadMoveChoices>(service => service.GetChoicesAsync(default!, default), ChoicesOf([LINA, MONA]));

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Workload, ART)));

        page.WaitForAssertion(() => Assert.Equal("false", page.Find("#reassign-11").GetAttribute("aria-expanded")));
        Assert.Empty(page.FindAll("#reassign-list-11"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void Dragging_a_bar_to_another_day_moves_it_by_the_days_between_and_offers_Undo(string code)
    {
        UseLanguage(code);
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        IReadOnlyList<UndoOffer> offers = OffersDuring(() => Drop(page, new SlotDrop(RIG, MONAS_ROW, 3, MONAS_ROW, 5, null)));

        WorkloadMoveForm sent = Assert.Single(SentMoves());
        Assert.Equal((WorkloadScope.OfTeam(ART), RIG, 2, null), (sent.Scope, sent.TaskId, sent.Days, sent.Seat));
        Assert.Equal("Rig", Assert.Single(offers).TaskName);
    }

    [Fact]
    public void Dropping_a_bar_on_another_members_week_reassigns_it_and_moves_it_by_whole_weeks()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        Drop(page, new SlotDrop(RIG, MONAS_ROW, 3, "2-5", null, 1));

        WorkloadMoveForm sent = Assert.Single(SentMoves());
        Assert.Equal((7, new WorkloadSeat(CHARACTERS, SARA.Id)), (sent.Days, sent.Seat));
    }

    [Theory]
    [InlineData(1, 7)]
    [InlineData(0, 0)]
    public void A_bar_held_by_its_name_past_its_days_moves_by_the_weeks_from_its_own(int week, int days)
    {
        UseLanguage("en");
        Server.Answer<IWorkloadService, WorkloadDetail>(service => service.GetAsync(default!, default), Workload(new TriageRights(true, false)));
        IRenderedComponent<WorkloadPage> page = RenderPage();

        Drop(page, new SlotDrop(POSTER, "intake-1", 7, MONAS_ROW, null, week));

        Assert.Equal(days, Assert.Single(SentMoves()).Days);
    }

    [Fact]
    public void Dropping_a_bar_on_another_members_name_reassigns_it_on_the_same_days_and_on_its_own_row_moves_nothing()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        Drop(page, new SlotDrop(RIG, MONAS_ROW, 2, MONAS_ROW, null, null));
        Drop(page, new SlotDrop(RIG, MONAS_ROW, 2, "1-3", null, null));

        WorkloadMoveForm sent = Assert.Single(SentMoves());
        Assert.Equal((0, new WorkloadSeat(ART, LINA.Id)), (sent.Days, sent.Seat));
    }

    [Fact]
    public void Only_work_in_the_view_can_be_dragged_and_lanes_names_and_weeks_take_it()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        Assert.Equal(1, _dragging.SlotsEnabled);
        Assert.Equal([true, false, false], page.FindAll("#workload-tasks-1-4 .workload-task").Select(bar => bar.HasAttribute("data-slot-item")));
        Assert.Equal(MONAS_ROW, page.Find("#workload-tasks-1-4[data-slot-list]").GetAttribute("data-drop-slot"));
        Assert.Equal(14, page.FindAll("#workload-tasks-1-4 [data-drop-day]").Count);
        Assert.Equal(MONAS_ROW, page.Find("#workload-member-1-4").GetAttribute("data-drop-slot"));
        Assert.Equal("1", page.Find("#workload-cell-1-4-2026-12-13").GetAttribute("data-drop-week"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void A_portfolios_Reassign_list_offers_a_teammate_with_no_row_at_no_load(string code)
    {
        UseLanguage(code);
        WorkloadDetail team = Workload();
        Server.Answer<IWorkloadService, WorkloadDetail>(service => service.GetAsync(default!, default),
            team with { Scope = WorkloadScope.OfPortfolio(PROGRAMME), Groups = [team.Groups[0] with { Members = [team.Groups[0].Members[1]], Intake = null }] });
        Server.Answer<IWorkloadMoveService, WorkloadMoveChoices>(service => service.GetChoicesAsync(default!, default),
            new WorkloadMoveChoices(null, [new WorkloadReassignChoice(new WorkloadSeat(ART, LINA.Id), LINA, false, null), new WorkloadReassignChoice(new WorkloadSeat(ART, MONA.Id), MONA, false, null)]));
        IRenderedComponent<WorkloadPage> page = Render<WorkloadPage>(parameters => parameters.Add(shown => shown.PortfolioId, PROGRAMME));
        page.WaitForElement("#workload-member-1-4");

        page.Find("#workload-cell-1-4-2026-12-06 .workload-cell-open").Click();
        page.WaitForElement("#reassign-11");
        page.Find("#reassign-11").Click();

        Assert.Equal(["Lina Al-Harbi"], page.FindAll("#reassign-list-11 .workload-seat").Select(seat => seat.QuerySelector(".wrap-anywhere")!.TextContent.Trim()));
        Assert.Equal("0", page.Find("#reassign-11-1-3 .workload-seat-load").TextContent);
        Assert.False(page.Find("#reassign-11-1-3").HasAttribute("disabled"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Week of 6 Dec", "Week earlier", "Week later", "Reassign", "You can't assign them directly. Drag the task onto their row to hand it off to the Intake of Characters.", "Other work moves only from its own task.", "Only a lead or Dispatcher of the team, or of a team above it, can assign its tasks when it is lead-only. Otherwise its members can, but Guests and people outside it cannot unless they lead or dispatch for a team above it.")]
    [InlineData("ar", "أسبوع 6 ديسمبر", "تقديم أسبوع", "تأخير أسبوع", "إعادة الإسناد", "لا يمكنك إسنادها إليه مباشرة. اسحب المهمة إلى صفّه لتسليمها إلى طلبات فريق Characters.", "يُنقل العمل الآخر من مهمته فقط.", "عندما يقتصر الإسناد على القيادة، لا يسند مهام الفريق إلا قائده أو موزّعوه، أو قائد فريق أعلى منه أو موزّعوه. وفيما عدا ذلك يسندها أعضاؤه، أما الضيوف ومن هم خارجه فلا يسندون إلا إذا كانوا قادة أو موزّعين في فريق أعلى منه.")]
    public void Clicking_a_week_opens_a_pane_of_its_tasks_with_Reassign_greying_all_but_those_the_person_assigns_directly(
        string code, string week, string earlier, string later, string reassign, string byDragging, string otherNote, string notAllowed)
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
        Assert.False(page.Find("#reassign-11-1-3").HasAttribute("disabled"));
        Assert.True(page.Find("#reassign-11-1-6").HasAttribute("disabled"));
        Assert.Contains(notAllowed, page.Find("#reassign-11-1-6").TextContent);
        Assert.True(page.Find("#reassign-11-2-5").HasAttribute("disabled"));
        Assert.Contains(byDragging, page.Find("#reassign-11-2-5").TextContent);
        Assert.Equal("1/6", page.Find("#reassign-11-2-5 .workload-seat-load").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Week of 13 Dec")]
    [InlineData("ar", "أسبوع 13 ديسمبر")]
    public void Tapping_a_bar_on_a_phone_opens_the_pane_of_the_week_tapped_as_a_bottom_sheet_and_tapping_it_again_keeps_it_open(string code, string week)
    {
        UseLanguage(code);
        _document.IsNarrow = true;
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        page.FindAll("#workload-tasks-1-4 .workload-task")[0].QuerySelectorAll(".workload-task-week")[1].Click();
        page.WaitForElement("#week-earlier-11");
        page.FindAll("#workload-tasks-1-4 .workload-task")[0].QuerySelectorAll(".workload-task-week")[1].Click();

        Assert.Equal(week, page.Find("#workload-week-pane header p").TextContent.Trim());
        AssertIsSheet(page);
        Assert.Contains("is-picked", page.Find("#workload-cell-1-4-2026-12-13").ClassList);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Tapping_a_week_on_a_phone_opens_its_pane_as_a_bottom_sheet()
    {
        UseLanguage("en");
        _document.IsNarrow = true;
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-cell-1-4-2026-12-06 .workload-cell-open").Click();
        page.WaitForElement("#week-earlier-11");

        AssertIsSheet(page);
    }

    [Fact]
    public void Clicking_a_bar_on_a_wide_screen_shows_its_whole_name_and_opens_no_pane()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        page.Find("#workload-tasks-1-4 .workload-task-week").Click();

        Assert.Contains("is-shown", page.Find("#workload-tasks-1-4 .workload-task").ClassList);
        Assert.Empty(page.FindAll("#workload-week-pane"));
        Assert.Empty(page.FindAll(".workload-cell.is-picked"));
    }

    [Fact]
    public void The_pane_moves_a_task_a_week_and_reassigns_it_to_someone_the_person_assigns_directly()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-cell-1-4-2026-12-06 .workload-cell-open").Click();
        page.WaitForElement("#week-later-11");

        page.Find("#week-later-11").Click();
        page.Find("#reassign-11").Click();
        page.Find("#reassign-11-1-3").Click();

        Assert.Equal([(7, null), (0, new WorkloadSeat(ART, LINA.Id))], SentMoves().Select(form => (form.Days, form.Seat)));
    }

    [Theory]
    [InlineData("en", "Assigned to Sara Al-Noor", "Due date changed to")]
    [InlineData("ar", "مسندة إلى Sara Al-Noor", "تغيّر تاريخ الاستحقاق إلى")]
    public void Undo_after_a_drop_that_also_reassigned_shows_both_the_assignment_and_the_dates(string code, string assigned, string moved)
    {
        UseLanguage(code);
        DateChangeResult dates = Moved();
        AssignmentChangeResult assignment = new() { UndoToken = dates.UndoToken, AssigneeName = SARA.Name, TeamName = "Characters" };
        Server.Answer<IWorkloadMoveService, WorkloadMoveResult>(service => service.MoveAsync(default!, default), new WorkloadMoveResult(dates, false, assignment));
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        Drop(page, new SlotDrop(RIG, MONAS_ROW, 3, "2-5", null, 1));

        message.WaitForAssertion(() =>
        {
            Assert.Contains(assigned, message.Find("#undo-message [role=status]").TextContent);
            Assert.Contains(moved, message.Find("#undo-dates-line").TextContent);
        });
    }

    [Theory]
    [InlineData("en", "Assigned to Mona Al-Saud", "Due date changed to")]
    [InlineData("ar", "مسندة إلى Mona Al-Saud", "تغيّر تاريخ الاستحقاق إلى")]
    public void Undo_after_assigning_an_Intake_task_on_the_same_day_shows_the_Due_date_change_and_shifted_dependents(string code, string assigned, string moved)
    {
        UseLanguage(code);
        Guid token = Guid.NewGuid();
        DateChangeResult acceptedDates = new()
        {
            UndoToken = token,
            Due = new DateMove(WEEK.AddDays(2), WEEK.AddDays(4)),
            Shifted = [new ShiftedTask(31, "Ink", new DateMove(WEEK.AddDays(5), WEEK.AddDays(7)), default)],
        };
        AssignmentChangeResult assignment = new() { UndoToken = token, AssigneeName = MONA.Name, TeamName = "Art", Dates = acceptedDates };
        Server.Answer<IWorkloadService, WorkloadDetail>(service => service.GetAsync(default!, default), Workload(new TriageRights(true, false)));
        Server.Answer<IWorkloadMoveService, WorkloadMoveResult>(service => service.MoveAsync(default!, default), new WorkloadMoveResult(new DateChangeResult(), false, assignment));
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<WorkloadPage> page = RenderPage();

        Drop(page, new SlotDrop(POSTER, "intake-1", 2, MONAS_ROW, 2, null));

        message.WaitForAssertion(() =>
        {
            Assert.Contains(assigned, message.Find("#undo-message [role=status]").TextContent);
            Assert.Contains(moved, message.Find("#undo-dates-line").TextContent);
            Assert.Contains("Ink", message.Find("#undo-message").TextContent);
        });
    }

    [Theory]
    [InlineData("en", "Rig now waits in the Intake of Characters, with Sara Al-Noor as Suggested assignee.",
        "Sent to the Intake of Characters, suggesting Sara Al-Noor")]
    [InlineData("ar", "تنتظر Rig الآن في طلبات فريق Characters، وSara Al-Noor المُسنَد إليه المقترح.",
        "أُرسلت إلى طلبات فريق Characters، باقتراح Sara Al-Noor")]
    public void Dropping_on_a_member_the_person_may_not_assign_hands_the_task_off_to_their_Intake_and_offers_Undo(string code, string sent, string undoHeadline)
    {
        UseLanguage(code);
        DateChangeResult dates = Moved();
        AssignmentChangeResult assignment = new() { UndoToken = dates.UndoToken, TeamName = "Characters", SuggestedAssigneeName = SARA.Name, IsInIntake = true };
        Server.Answer<IWorkloadMoveService, WorkloadMoveResult>(service => service.MoveAsync(default!, default), new WorkloadMoveResult(dates, true, assignment));
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        Drop(page, new SlotDrop(RIG, MONAS_ROW, 3, "2-5", null, 1));

        page.WaitForAssertion(() => Assert.Equal(sent, page.Find("#workload-suggested").TextContent.Trim()));
        message.WaitForAssertion(() => Assert.Contains(undoHeadline, message.Find("#undo-message [role=status]").TextContent));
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
    public void A_task_whose_moves_cannot_be_read_says_why_in_the_pane()
    {
        UseLanguage("en");
        Server.Refuse<IWorkloadMoveService, WorkloadMoveChoices>(service => service.GetChoicesAsync(default!, default), Refusal.OtherWorkNotMoved);
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-cell-1-4-2026-12-06 .workload-cell-open").Click();

        page.WaitForAssertion(() => Assert.Equal("Other work and private tasks move only from their own task.", page.Find("#workload-week-task-11 [role=alert]").TextContent.Trim()));
        Assert.Empty(page.FindAll("#week-earlier-11"));
    }

    [Fact]
    public void A_refused_drop_says_why()
    {
        UseLanguage("en");
        Server.Refuse<IWorkloadMoveService, WorkloadMoveResult>(service => service.MoveAsync(default!, default), Refusal.AssignmentNotAllowed);
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        Drop(page, new SlotDrop(RIG, MONAS_ROW, 3, "2-5", null, null));

        page.WaitForAssertion(() => Assert.Equal("Only a lead or Dispatcher of the team, or of a team above it, can assign its tasks when it is lead-only. Otherwise its members can, but Guests and people outside it cannot unless they lead or dispatch for a team above it.", page.Find("[role=alert]").TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "Intake", "Art intake")]
    [InlineData("ar", "طلبات الفريق", "طلبات فريق Art")]
    public void A_lead_sees_each_groups_dated_Intake_tasks_above_its_members_and_drags_one_onto_a_member_to_assign_it(string code, string row, string pane)
    {
        UseLanguage(code);
        Server.Answer<IWorkloadService, WorkloadDetail>(service => service.GetAsync(default!, default), Workload(new TriageRights(true, false)));
        IRenderedComponent<WorkloadPage> page = RenderPage();

        Drop(page, new SlotDrop(POSTER, "intake-1", 2, MONAS_ROW, 9, null));
        page.Find("#workload-intake-tasks-1 .workload-task").Click();
        page.WaitForElement("#reassign-21-1-3");
        Assert.Equal(pane, page.Find("#workload-intake-pane header h2").TextContent.Trim());
        page.Find("#reassign-21-1-3").Click();

        Assert.Empty(page.FindAll("#workload-intake-pane"));
        Assert.Equal(row, page.Find("#workload-intake-1").TextContent.Trim());
        Assert.Equal(["workload-intake-1", "workload-member-1-3", "workload-member-1-4", "workload-member-1-6", "workload-member-2-5"],
            page.FindAll(".workload-name[id]").Select(name => name.Id));
        Assert.True(page.Find("#workload-intake-tasks-1 .workload-task").HasAttribute("data-slot-item"));
        Assert.Equal("intake-1", page.Find("#workload-intake-tasks-1").GetAttribute("data-drop-slot"));
        Assert.Equal([(POSTER, 7, new WorkloadSeat(ART, MONA.Id)), (POSTER, 0, new WorkloadSeat(ART, LINA.Id))], SentMoves().Select(form => (form.TaskId, form.Days, form.Seat)));
        Assert.Empty(page.FindAll("#workload-claim-21"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Claim", "Poster is now assigned to you.")]
    [InlineData("ar", "أتولاها", "Poster مُسنَدة إليك الآن.")]
    public void A_member_takes_an_Intake_task_only_by_a_Claim_from_its_pane_and_is_told_so(string code, string claim, string words)
    {
        UseLanguage(code);
        List<string> said = [];
        Services.GetRequiredService<IShortcuts>().Said += Hear;
        Server.Answer<IWorkloadService, WorkloadDetail>(service => service.GetAsync(default!, default), Workload(new TriageRights(false, true)));
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-intake-tasks-1 .workload-task").Click();

        Assert.False(page.Find("#workload-intake-tasks-1 .workload-task").HasAttribute("data-slot-item"));
        Assert.Equal(claim, page.Find("#workload-claim-21").TextContent.Trim());
        Assert.Empty(page.FindAll("#reassign-list-21"));
        Assert.Empty(Server.CallsTo<IWorkloadMoveService>(service => service.GetChoicesAsync(default!, default)));
        page.Find("#workload-claim-21").Click();
        Assert.Equal(POSTER, Assert.Single(Server.Sent<IIntakeService, long>(service => service.ClaimAsync(0, default))));
        Assert.Equal(words, Assert.Single(said).Replace("\u2068", string.Empty).Replace("\u2069", string.Empty));

        void Hear(object? sender, string told) => said.Add(told);
    }

    [Fact]
    public void Dropping_an_Intake_bar_on_another_day_of_its_own_row_moves_only_its_dates_and_on_a_member_of_another_group_assigns_them()
    {
        UseLanguage("en");
        Server.Answer<IWorkloadService, WorkloadDetail>(service => service.GetAsync(default!, default), Workload(new TriageRights(true, false)));
        IRenderedComponent<WorkloadPage> page = RenderPage();

        Drop(page, new SlotDrop(POSTER, "intake-1", 2, "intake-1", 4, null));
        Drop(page, new SlotDrop(POSTER, "intake-1", 2, "intake-1", 2, null));
        Drop(page, new SlotDrop(POSTER, "intake-1", 2, "2-5", null, null));

        Assert.Equal([(POSTER, 2, null), (POSTER, 0, new WorkloadSeat(CHARACTERS, SARA.Id))], SentMoves().Select(form => (form.TaskId, form.Days, form.Seat)));
    }

    [Theory]
    [InlineData("en", "Poster now waits in the Intake of Characters, with Sara Al-Noor as Suggested assignee.")]
    [InlineData("ar", "الآن في طلبات فريق")]
    public void Dropping_an_Intake_bar_on_a_member_of_another_group_the_person_may_not_assign_hands_it_off_to_their_Intake(string code, string sent)
    {
        UseLanguage(code);
        Server.Answer<IWorkloadService, WorkloadDetail>(service => service.GetAsync(default!, default), Workload(new TriageRights(true, false)));
        Server.Answer<IWorkloadMoveService, WorkloadMoveResult>(service => service.MoveAsync(default!, default), new WorkloadMoveResult(new DateChangeResult(), true));
        IRenderedComponent<WorkloadPage> page = RenderPage();

        Drop(page, new SlotDrop(POSTER, "intake-1", 2, "2-5", null, null));

        Assert.Contains(sent, page.Find("#workload-suggested").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Only the team’s lead and Dispatchers triage its Intake.")]
    [InlineData("ar", "لا يعالج طلبات الفريق إلا قائده وموزّعو المهام فيه.")]
    public void Someone_who_neither_triages_nor_claims_sees_who_assigns_an_Intake_task(string code, string text)
    {
        UseLanguage(code);
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-intake-tasks-1 .workload-task").Click();

        Assert.Equal(text, page.Find("#workload-intake-triaged-by").TextContent.Trim());
        Assert.Empty(page.FindAll("#workload-claim-21"));
        Assert.Empty(page.FindAll("#reassign-list-21"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void Tapping_an_Intake_bar_on_a_phone_opens_its_pane_as_a_bottom_sheet_to_assign_from_and_tapping_it_again_keeps_it_open(string code)
    {
        UseLanguage(code);
        _document.IsNarrow = true;
        Server.Answer<IWorkloadService, WorkloadDetail>(service => service.GetAsync(default!, default), Workload(new TriageRights(true, false)));
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-intake-tasks-1 .workload-task").Click();
        page.WaitForElement("#reassign-21-1-3");
        page.Find("#workload-intake-tasks-1 .workload-task").Click();

        IReadOnlyList<string> classes = page.Find("#workload-intake-pane").ClassList.ToList();
        Assert.Contains("bottom-0", classes);
        Assert.DoesNotContain("inset-0", classes);
        Assert.NotNull(page.Find("#reassign-21-1-3"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Clicking_an_Intake_bar_on_a_wide_screen_shows_its_whole_name_and_opens_its_pane()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-intake-tasks-1 .workload-task").Click();

        Assert.Contains("is-shown", page.Find("#workload-intake-tasks-1 .workload-task").ClassList);
        Assert.NotNull(page.Find("#workload-intake-pane"));
    }

    [Fact]
    public void A_drop_on_a_portfolios_Workload_moves_the_task_on_that_portfolios_Workload()
    {
        UseLanguage("en");
        Server.Answer<IWorkloadService, WorkloadDetail>(service => service.GetAsync(default!, default), Workload() with { Scope = WorkloadScope.OfPortfolio(PROGRAMME), Name = "Programme" });
        IRenderedComponent<WorkloadPage> page = Render<WorkloadPage>(parameters => parameters.Add(shown => shown.PortfolioId, PROGRAMME));
        page.WaitForElement("#workload-member-1-4");

        Drop(page, new SlotDrop(RIG, MONAS_ROW, 3, "2-5", 3, null));

        WorkloadMoveForm sent = Assert.Single(SentMoves());
        Assert.Equal((WorkloadScope.OfPortfolio(PROGRAMME), RIG, new WorkloadSeat(CHARACTERS, SARA.Id)), (sent.Scope, sent.TaskId, sent.Seat));
    }

    /// <summary>Asserts the week pane rises from the bottom of a narrow screen, leaving the page above it in view, instead of covering the page.</summary>
    [Fact]
    public void A_task_moved_to_another_member_is_theirs_before_the_server_answers_and_returns_when_that_is_refused()
    {
        UseLanguage("en");
        TaskCompletionSource<WorkloadMoveResult> moving = Server.Hold<IWorkloadMoveService, WorkloadMoveResult>(service => service.MoveAsync(default!, default));
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();
        Assert.Equal(2, CountOf(page, MONA));

        page.InvokeAsync(() => _ = _dragging.DropOnSlotAsync(new SlotDrop(RIG, MONAS_ROW, 3, "2-5", 3, null)));

        page.WaitForAssertion(() => Assert.Equal((1, 1), (CountOf(page, MONA), CountOf(page, SARA))));
        moving.SetException(new RefusedException(Refusal.AssignmentNotAllowed));
        page.WaitForAssertion(() => Assert.Equal((2, 0), (CountOf(page, MONA), CountOf(page, SARA))));
        Assert.NotEmpty(page.FindAll("[role=alert]"));

        static int CountOf(IRenderedComponent<WorkloadPage> shown, PersonSummary person) =>
            shown.FindComponent<WorkloadGrid>().Instance.Workload.Groups.SelectMany(group => group.Members).Single(member => member.Person.Id == person.Id).Tasks.Count(task => task.TaskId is not null);
    }

    [Fact]
    public void A_week_opened_offers_its_moves_before_the_server_says_who_may_take_the_task()
    {
        UseLanguage("en");
        TaskCompletionSource<WorkloadMoveChoices> choices = Server.Hold<IWorkloadMoveService, WorkloadMoveChoices>(service => service.GetChoicesAsync(default!, default));
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-cell-1-4-2026-12-06 .workload-cell-open").Click();
        page.Find("#reassign-11").Click();

        Assert.False(page.Find("#week-later-11").HasAttribute("disabled"));
        Assert.Empty(page.FindAll("#reassign-list-11"));
        choices.SetResult(new WorkloadMoveChoices(null, [new WorkloadReassignChoice(new WorkloadSeat(ART, LINA.Id), LINA, false, null)]));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#reassign-list-11")));
    }

    private static void AssertIsSheet(IRenderedComponent<WorkloadPage> page)
    {
        IReadOnlyList<string> classes = page.Find("#workload-week-pane").ClassList.ToList();
        Assert.Contains("bottom-0", classes);
        Assert.DoesNotContain("inset-0", classes);
    }

    private static DateChangeResult Moved() =>
        new() { UndoToken = Guid.NewGuid(), Due = new DateMove(WEEK.AddDays(8), WEEK.AddDays(10)), Start = new DateMove(WEEK.AddDays(1), WEEK.AddDays(3)) };

    private static WorkloadDetail Workload(TriageRights triage = default)
    {
        WorkloadWeek[] weeks = [new(WEEK, 1, 1, 1), new(WEEK.AddDays(7), 1, 0, 0)];
        WorkloadWeek[] idle = [new(WEEK, 1, 0, 0), new(WEEK.AddDays(7), 0, 0, 0)];
        return new WorkloadDetail(WorkloadScope.OfTeam(ART), "Art", WeeklyCapacityMeasure.TASK_COUNT, weeks.Select(week => week.Start).ToList(), WEEK,
            [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday],
            [
                new WorkloadGroup(ART, "Art", [new WorkloadMember(LINA, 6, idle, []), new WorkloadMember(MONA, 6, weeks, TASKS), new WorkloadMember(HALA, 6, idle, [])],
                    new WorkloadIntake([new WorkloadTask(POSTER, "Poster", "Spring release", WEEK.AddDays(2), WEEK.AddDays(2), WorkloadTaskKind.InView)], triage)),
                new WorkloadGroup(CHARACTERS, "Characters", [new WorkloadMember(SARA, 6, idle, [])], new WorkloadIntake([], triage)),
            ]);
    }

    /// <summary>The Workload with <paramref name="tasks" /> as Mona's.</summary>
    private static WorkloadDetail WithMonasTasks(IReadOnlyList<WorkloadTask> tasks)
    {
        WorkloadDetail workload = Workload();
        return workload with
        {
            Groups = workload.Groups.Select(group => group with { Members = group.Members.Select(member => member.Person == MONA ? member with { Tasks = tasks } : member).ToList() }).ToList(),
        };
    }

    /// <summary>The moves of a task that <paramref name="people" />, all of Art, can take.</summary>
    private static WorkloadMoveChoices ChoicesOf(IReadOnlyList<PersonSummary> people) =>
        new(null, people.Select(person => new WorkloadReassignChoice(new WorkloadSeat(ART, person.Id), person, false, null)).ToList());

    /// <summary>Drops a bar as the browser reports it.</summary>
    private void Drop(IRenderedComponent<WorkloadPage> page, SlotDrop drop) => page.InvokeAsync(() => _dragging.DropOnSlotAsync(drop)).GetAwaiter().GetResult();

    private IReadOnlyList<WorkloadMoveForm> SentMoves() => Server.Sent<IWorkloadMoveService, WorkloadMoveForm>(service => service.MoveAsync(default!, default));

    private IRenderedComponent<WorkloadPage> RenderPage()
    {
        IRenderedComponent<WorkloadPage> page = Render<WorkloadPage>(parameters => parameters.Add(shown => shown.TeamId, ART));
        page.WaitForElement("#workload-member-1-4");
        return page;
    }

    /// <summary>The Undo offers made while <paramref name="act" /> runs.</summary>
    private List<UndoOffer> OffersDuring(Action act)
    {
        List<UndoOffer> offers = [];
        IUndoOffers source = Services.GetRequiredService<IUndoOffers>();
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

        void Record(object? sender, UndoOffer offer) => offers.Add(offer);
    }
}
