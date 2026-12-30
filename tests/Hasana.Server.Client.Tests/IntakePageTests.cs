using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Intake;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Tests.Extensions;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class IntakePageTests : LocalisedContextBase
{
    /// <summary>The first request, which the reader may not triage, and it once somebody else has it.</summary>
    private static readonly TaskDetail WAITING = DefaultServerAnswers.SETUP_TASK_DETAIL with { Assignee = null, AssigneeTeam = new AssigneeTeam(1, "Art"), Triage = default };
    private static readonly TaskDetail TAKEN = WAITING with { Assignee = PersonSummary.Named(9, "Omar Said") };

    private readonly StubChangeFeed _feed = new();
    private readonly StubBrowserElements _elements = new();

    public IntakePageTests()
    {
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
    }

    [Theory]
    [InlineData("en", "Requested by Mona Al-Saud", "Suggested assignee: Huda Karim", "Nothing is waiting here.")]
    [InlineData("ar", "طالب المهمة Mona Al-Saud", "المُسنَد إليه المقترح: Huda Karim", "لا شيء ينتظر هنا.")]
    public void The_Intake_lists_each_teams_waiting_tasks_under_its_name(string code, string requester, string suggested, string empty)
    {
        UseLanguage(code);

        IRenderedComponent<IntakePage> page = Show();

        Assert.Equal("Art", page.Find("h1").TextContent.Trim());
        Assert.Equal(["Art", "Characters"], page.FindAll("section[id^=intake-team-] h2").Select(heading => heading.TextContent.Trim()));
        Assert.Equal("Set up the rig", page.Find("#intake-task-21 a").TextContent.Trim());
        Assert.Equal("/teams/1/intake?task=21", page.Find("#intake-task-21 a").GetAttribute("href"));
        Assert.Equal(requester, page.Find("#intake-task-21 .intake-requester").TextContent.Trim());
        Assert.Equal(suggested, page.Find("#intake-task-21 .intake-suggested").TextContent.Trim());
        Assert.Equal(empty, page.Find("#intake-team-2 p").TextContent.Trim());
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Needs reassignment", "Assigned to Omar Salem")]
    [InlineData("ar", "بحاجة إلى إعادة إسناد", "مسندة إلى Omar Salem")]
    public void Tasks_to_reassign_are_listed_apart_under_their_team(string code, string heading, string assigned)
    {
        UseLanguage(code);
        Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default),
        [
            DefaultServerAnswers.INTAKE_GROUPS[0],
            DefaultServerAnswers.INTAKE_GROUPS[1] with { ToReassign = [new ReassignmentRow(21, "Ink the hero", WorkStatus.InProgress, new PersonSummary(9, "Omar Salem", "omar@alnoor.example"))] },
        ]);

        IRenderedComponent<IntakePage> page = Show();

        Assert.Empty(page.FindAll("#reassign-team-1"));
        Assert.Equal(heading, page.Find("#reassign-team-2 h3").TextContent.Trim());
        Assert.Equal("/teams/1/intake?task=21", page.Find("#reassign-task-21 a").GetAttribute("href"));
        Assert.Equal(assigned, page.Find("#reassign-task-21 .reassign-assignee").TextContent.Trim());
        Assert.Empty(page.FindAll("#intake-tasks-2"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Room for 2", "4 open", "2 due this week", "3 to review")]
    [InlineData("ar", "متسع لـ 2", "4 مفتوحة", "2 مستحقة هذا الأسبوع", "3 للمراجعة")]
    public void Triagers_see_each_members_load_against_capacity_with_waiting_reviews(string code, string room, string open, string due, string waiting)
    {
        UseLanguage(code);
        Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default),
        [
            DefaultServerAnswers.INTAKE_GROUPS[0] with
            {
                Members = [new MemberLoad(new PersonSummary(7, "Huda Karim", "huda@alnoor.example"), 4, 2, 1, 3)],
                MemberCapacity = 6, IsTriagedByReader = true,
            },
            DefaultServerAnswers.INTAKE_GROUPS[1],
        ]);

        IRenderedComponent<IntakePage> page = Show();

        Assert.Equal(room, page.Find("#member-load-1-7 .load-room").TextContent.Trim());
        Assert.Equal(open, page.Find("#member-load-1-7 .member-load-capacity").TextContent.Trim());
        Assert.Equal(due, page.Find("#member-load-1-7 .member-load-due").TextContent.Trim());
        Assert.Single(page.FindAll("#member-load-1-7 .load-capacity"));
        Assert.Equal(waiting, page.Find("#member-load-1-7 .member-load-waiting").TextContent.Trim());
        Assert.Empty(page.FindAll("#load-team-2"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Past triage target")]
    [InlineData("ar", "تجاوز مهلة الفرز")]
    public void Items_past_triage_target_show_a_flag(string code, string flag)
    {
        UseLanguage(code);
        Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default),
        [
            DefaultServerAnswers.INTAKE_GROUPS[0] with
            {
                Tasks = [DefaultServerAnswers.INTAKE_GROUPS[0].Tasks[0] with { IsPastTriageTarget = true }],
            },
            DefaultServerAnswers.INTAKE_GROUPS[1],
        ]);

        IRenderedComponent<IntakePage> page = Show();

        Assert.Equal(flag, page.Find("#intake-task-21 .intake-past-target").TextContent.Trim());
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_request_is_assigned_to_a_member_from_its_card_with_room_shown_beside_each_name()
    {
        UseLanguage("en");
        Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default),
        [
            DefaultServerAnswers.INTAKE_GROUPS[0] with
            {
                Members = [new MemberLoad(new PersonSummary(7, "Huda Karim", "huda@alnoor.example"), 4, 2, 1, 3), new MemberLoad(new PersonSummary(8, "Mona Al-Saud", "mona@alnoor.example"), 6, 0, 0, 0)],
                MemberCapacity = 6, IsTriagedByReader = true,
            },
            DefaultServerAnswers.INTAKE_GROUPS[1],
        ]);
        IRenderedComponent<IntakePage> page = Show();

        Assert.Equal("Assign", page.Find("#intake-assign-21").TextContent.Trim());
        Assert.Equal(2, page.OptionsOf("intake-assign-21").Count);
        page.Pick("intake-assign-21", 0);

        AssignTaskForm sent = Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        Assert.Equal((21L, (long?)7, (long?)1), (sent.TaskId, sent.PersonId, sent.TeamId));
        Assert.Equal("intake-tasks-1", _elements.Focused[^1]);
    }

    [Theory]
    [InlineData("en", "Assignee: Huda Karim", "Set a Due date to assign this task from the Intake.")]
    [InlineData("ar", "المُسنَد إليه: Huda Karim", "حدّد تاريخ استحقاق لإسناد هذه المهمة من طلبات الفريق.")]
    public void A_request_with_neither_date_asks_for_the_Due_date_before_it_is_assigned(string code, string assignee, string refused)
    {
        UseLanguage(code);
        IntakeGroup group = TwoRequests();
        Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default),
            [group with { Tasks = [group.Tasks[0] with { IsDueDateNeeded = true }, group.Tasks[1]] }]);
        IRenderedComponent<IntakePage> page = Show();

        page.Pick("intake-assign-21", 0);

        Assert.Equal(assignee, page.Find("#intake-assignee").TextContent.Trim());
        page.Find("#intake-accept-form").Submit();
        Assert.Contains(refused, page.Find("#intake-accept").TextContent);
        Assert.Empty(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        AssertFitsAPhone(page);

        page.Find("#intake-due-date").Click();
        IElement day = page.Find("#intake-due-date-menu [data-date]");
        DateOnly picked = DateOnly.Parse(day.GetAttribute("data-date")!, CultureInfo.InvariantCulture);
        day.Click();
        page.Find("#intake-accept-form").Submit();

        AssignTaskForm sent = Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        Assert.Equal((21L, (long?)7, (long?)1, (DateOnly?)picked), (sent.TaskId, sent.PersonId, sent.TeamId, sent.DueDate));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task A_team_with_nobody_to_assign_still_offers_every_other_way_out_of_its_Intake(string code)
    {
        UseLanguage(code);
        AnswerIntake(TwoRequests() with { Members = [] });
        IRenderedComponent<IntakePage> page = Show();

        Assert.Equal(["intake-forward-21", "intake-merge-21", "intake-actions-21-button"], page.FindAll("#intake-task-21 .intake-actions button[id^=intake-]").Select(button => button.Id).Where(id => id!.EndsWith("-21") || id.EndsWith("-button")));
        ShortcutTarget row = page.FindComponent<RowHighlight>().Instance.Rows.Single(target => target.TaskId == 21);
        Assert.Equal([Shortcut.ForwardTask, Shortcut.MergeTask, Shortcut.AskRequester, Shortcut.DeclineTask], row.Actions.Select(action => action.Shortcut));
        AssertFitsAPhone(page);

        await page.Find("#intake-actions-21-button").ClickAsync();
        await page.Find("#intake-decline-21").ClickAsync();
        await page.Find("#intake-decline-reason").ChangeAsync("Out of scope");
        await page.Find("#intake-decline-form").SubmitAsync();

        Assert.Equal(21, Assert.Single(Server.Sent<IIntakeService, DeclineForm>(service => service.DeclineAsync(default!, default))).TaskId);
    }

    [Fact]
    public void Someone_who_does_not_triage_an_Intake_is_offered_no_way_out_of_it()
    {
        UseLanguage("en");
        AnswerIntake(TwoRequests() with { Members = [], IsTriagedByReader = false });

        IRenderedComponent<IntakePage> page = Show();

        Assert.Empty(page.FindAll(".intake-actions"));
    }

    [Theory]
    [InlineData("en", 1, true, "Nothing you can see is waiting here.", "1 private task you can't see")]
    [InlineData("en", 3, false, null, "3 private tasks you can't see")]
    [InlineData("ar", 1, true, "لا شيء مما يمكنك رؤيته ينتظر هنا.", "مهمة خاصة واحدة لا يمكنك رؤيتها")]
    [InlineData("ar", 3, false, null, "3 مهام خاصة لا يمكنك رؤيتها")]
    public void An_Intake_says_how_many_waiting_tasks_the_person_may_not_see(string code, int count, bool isEmpty, string? empty, string words)
    {
        UseLanguage(code);
        IntakeGroup group = TwoRequests() with { HiddenCount = count };
        AnswerIntake(isEmpty ? group with { Tasks = [] } : group);

        IRenderedComponent<IntakePage> page = Show();

        Assert.Equal(words, page.Find("#intake-private-1").TextContent.Trim());
        if (isEmpty)
            Assert.Equal(empty, page.Find("#intake-tasks-1").TextContent.Trim());

        AssertFitsAPhone(page);
    }

    [Fact]
    public void An_Intake_without_tasks_hidden_from_the_person_says_nothing_of_them()
    {
        UseLanguage("en");
        AnswerIntake(TwoRequests() with { Tasks = [] });

        IRenderedComponent<IntakePage> page = Show();

        Assert.Equal("Nothing is waiting here.", page.Find("#intake-tasks-1").TextContent.Trim());
        Assert.Empty(page.FindAll("#intake-private-1"));
    }

    [Theory]
    [InlineData("en", "Unassigned", "Choose a person.")]
    [InlineData("ar", "غير مُسنَد", "اختر شخصًا.")]
    public async Task Accepting_with_nobody_suggested_starts_with_nobody_and_is_refused_until_a_person_is_picked(string code, string nobody, string refused)
    {
        UseLanguage(code);
        AnswerTask(WAITING with { Triage = new TriageRights(CanTriage: true, CanClaim: false), RequestedDate = new DateOnly(2026, 12, 10), SuggestedAssignee = null });
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));
        Assert.Equal(nobody, pane.Find("#accept-assignee").TextContent.Trim());

        await pane.Find("#accept-task-form").SubmitAsync();

        Assert.Equal(refused, pane.Find("#accept-assignee-refusal").TextContent.Trim());
        Assert.Single(pane.FindAll("#accept-task [data-refusal]"));
        Assert.Empty(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));

        pane.Pick("accept-assignee", 1);
        await pane.Find("#accept-task-form").SubmitAsync();

        Assert.Equal(8, Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default))).PersonId);
    }

    [Theory]
    [InlineData("en", "Set up the rig is now assigned to you.")]
    [InlineData("ar", "Set up the rig مُسنَدة إليك الآن.")]
    public async Task Claiming_says_that_the_task_is_the_persons_and_offers_no_Undo(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        List<string> said = Said();
        IRenderedComponent<TaskPane> pane = ShowTriaged(new TriageRights(CanTriage: false, CanClaim: true));

        await pane.Find("#claim-task").ClickAsync();

        Assert.Equal(words, Assert.Single(said).Replace("\u2068", string.Empty).Replace("\u2069", string.Empty));
        Assert.Empty(message.FindAll("#undo-button"));
    }

    [Theory]
    [InlineData("en", ActorKind.Person, 8L, "took the task")]
    [InlineData("ar", ActorKind.Person, 8L, "تولّى المهمة")]
    [InlineData("en", ActorKind.Person, 7L, "assigned the task to Huda Karim")]
    [InlineData("en", ActorKind.Agent, 8L, "assigned the task to Mona Al-Saud")]
    public void The_history_says_that_a_person_took_the_task_only_when_they_assigned_it_to_themselves(string code, ActorKind kind, long assigneeId, string told)
    {
        UseLanguage(code);
        PersonSummary mona = new(8, "Mona Al-Saud", "mona@alnoor.example");
        PersonSummary assignee = assigneeId == mona.Id ? mona : new PersonSummary(assigneeId, "Huda Karim", "huda@alnoor.example");

        IRenderedComponent<ActivitySentence> sentence = Render<ActivitySentence>(parameters => parameters
            .Add(shown => shown.Entry, new ActivityView(mona.AsActor() with { Kind = kind }, default, Domain.Activity.ActivityKind.Assigned, null, null, assignee)));

        Assert.EndsWith(told, string.Concat(sentence.Nodes.Select(node => node.TextContent)).Trim());
    }

    [Fact]
    public void Accepting_in_the_pane_without_a_Due_date_is_refused_before_it_is_sent()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = ShowTriaged(new TriageRights(CanTriage: true, CanClaim: false));
        pane.Pick("accept-assignee", 0);

        pane.Find("#accept-task-form").Submit();

        Assert.Contains("Set a Due date to assign this task from the Intake.", pane.Find("#accept-task").TextContent);
        Assert.Empty(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
    }

    [Fact]
    public void Triaging_the_open_request_opens_the_next_with_focus_in_the_pane()
    {
        UseLanguage("en");
        AnswerTwoRequests();
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/teams/1/intake?task=21");
        IRenderedComponent<IntakePage> page = Show();

        page.Pick("intake-assign-21", 0);

        Assert.Equal("/teams/1/intake?task=22", new Uri(navigation.Uri).PathAndQuery);
        Assert.Equal(TaskPane.PANE_ID, _elements.Focused[^1]);
    }

    [Theory]
    [InlineData("assign")]
    [InlineData("forward")]
    [InlineData("merge")]
    [InlineData("decline")]
    public async Task A_triaged_request_leaves_before_the_server_answers_and_comes_back_when_it_is_refused(string way)
    {
        UseLanguage("en");
        AnswerTwoRequests();
        IRenderedComponent<IntakePage> page = Show();
        Action<Exception> refuse = Hold(way);

        Task triaging = TriageAsync(page, way);

        page.WaitForAssertion(() => Assert.Equal(["intake-task-22"], page.FindAll("#intake-tasks-1 li[id^=intake-task-]").Select(row => row.Id)));
        page.WaitForAssertion(() => Assert.Equal("intake-open-22", _elements.Focused[^1]));

        refuse(new RefusedException(Refusal.NotInIntake));
        await triaging;

        page.WaitForElement("#intake-task-21");
        Assert.Equal(["intake-task-21", "intake-task-22"], page.FindAll("#intake-tasks-1 li[id^=intake-task-]").Select(row => row.Id));
        Assert.Contains("The task no longer waits in an Intake.", page.Markup);
    }

    [Theory]
    [InlineData("en", "ask", "claimed", "The task is no longer in the Intake. \u2068Omar Said\u2069 has it now.")]
    [InlineData("ar", "decline", "claimed", "لم تعد المهمة في طلبات الفريق، وهي الآن لدى \u2068Omar Said\u2069.")]
    [InlineData("en", "accept", "claimed", "The task is no longer in the Intake. \u2068Omar Said\u2069 has it now.")]
    [InlineData("en", "decline", "forwarded", "The task is no longer in the Intake. \u2068Design\u2069 has it now.")]
    [InlineData("en", "decline", "hidden", "The task no longer waits in an Intake.")]
    [InlineData("ar", "ask", "hidden", "لم تعد المهمة في طلبات الفريق.")]
    public async Task A_dialog_open_on_a_request_that_somebody_else_took_closes_with_a_message(string code, string dialog, string how, string message)
    {
        UseLanguage(code);
        AnswerTwoRequests(isDueDateNeeded: true);
        List<string> said = Said();
        IRenderedComponent<IntakePage> page = Show();
        OpenDialog(page, dialog);
        AnswerTaken(how);

        await TakeAsync(page);

        page.WaitForAssertion(() => Assert.Equal([message], said));
        Assert.Equal([$"intake-{dialog}"], _elements.ClosedDialogs);
    }

    [Fact]
    public async Task A_dialog_whose_request_only_left_the_list_stays_open()
    {
        UseLanguage("en");
        AnswerTwoRequests();
        List<string> said = Said();
        IRenderedComponent<IntakePage> page = Show();
        OpenDialog(page, "decline");
        AnswerTask(WAITING with { Triage = new TriageRights(CanTriage: true, CanClaim: true) });

        await TakeAsync(page);

        Assert.Empty(said);
        Assert.Empty(_elements.ClosedDialogs);
    }

    [Fact]
    public async Task A_closed_dialog_says_nothing_when_its_request_goes()
    {
        UseLanguage("en");
        AnswerTwoRequests();
        List<string> said = Said();
        IRenderedComponent<IntakePage> page = Show();
        OpenDialog(page, "decline");
        await page.Find("#intake-decline").TriggerEventAsync("onclose", EventArgs.Empty);
        AnswerTaken("claimed");

        await TakeAsync(page);

        Assert.Empty(said);
    }

    [Theory]
    [InlineData("decline")]
    [InlineData("accept")]
    public async Task Sending_a_dialog_after_somebody_else_took_the_request_ends_in_one_message(string dialog)
    {
        UseLanguage("en");
        AnswerTwoRequests(isDueDateNeeded: true);
        List<string> said = Said();
        IRenderedComponent<IntakePage> page = Show();
        OpenDialog(page, dialog);
        AnswerTaken("claimed");
        TaskCompletionSource<TaskDetail> reading = Server.HoldNext<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        await TakeAsync(page);
        Server.Refuse<IIntakeService, StatusChangeResult>(service => service.DeclineAsync(default!, default), Refusal.NotInIntake);
        Server.Refuse<ITaskService, AssignmentChangeResult>(service => service.AssignTaskAsync(default!, default), Refusal.NotInIntake);

        await page.Find($"#intake-{dialog}-form").SubmitAsync();
        reading.SetResult(TAKEN);

        page.WaitForAssertion(() => Assert.Equal(["The task is no longer in the Intake. \u2068Omar Said\u2069 has it now."], said));
    }

    [Fact]
    public async Task A_dialog_closes_with_a_message_when_reading_who_took_its_request_never_answers()
    {
        UseLanguage("en");
        FakeTimeProvider clock = new(DateTimeOffset.UnixEpoch);
        Services.AddSingleton<TimeProvider>(clock);
        AnswerTwoRequests();
        List<string> said = Said();
        IRenderedComponent<IntakePage> page = Show();
        OpenDialog(page, "decline");
        Server.Hold<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        await TakeAsync(page);
        Assert.Empty(said);

        clock.Advance(IntakeTriage.READ_LIMIT);

        page.WaitForAssertion(() => Assert.Equal(["The task no longer waits in an Intake."], said));
        Assert.Equal(["intake-decline"], _elements.ClosedDialogs);
    }

    [Fact]
    public async Task Undoing_an_assignment_puts_the_request_back_in_its_place()
    {
        UseLanguage("en");
        AnswerTwoRequests();
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        Guid token = Guid.NewGuid();
        Server.Answer<ITaskService, AssignmentChangeResult>(service => service.AssignTaskAsync(default!, default), AssignmentChangeResult.NONE with { UndoToken = token });
        IRenderedComponent<IntakePage> page = Show();
        Assert.Contains("4 open", page.Find("#member-load-1-7").TextContent);
        TaskCompletionSource<IReadOnlyList<IntakeGroup>> reading = Server.HoldNext<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default));
        await TriageAsync(page, "assign");
        Assert.Contains("5 open", page.Find("#member-load-1-7").TextContent);

        await message.WaitForElement("#undo-button").ClickAsync();

        Assert.Equal(["intake-task-21", "intake-task-22"], page.FindAll("#intake-tasks-1 li[id^=intake-task-]").Select(row => row.Id));
        Assert.Contains("4 open", page.Find("#member-load-1-7").TextContent);
        reading.SetResult([TwoRequests()]);
        message.WaitForAssertion(() => Assert.Equal(token, Assert.Single(Server.Sent<ITaskUndoService, Guid>(service => service.UndoAsync(default, default)))));
    }

    [Theory]
    [InlineData("en", "Waiting on Mona Al-Saud")]
    [InlineData("ar", "بانتظار Mona Al-Saud")]
    public void A_request_whose_Requester_was_asked_says_that_it_waits_on_them_and_can_still_be_triaged(string code, string words)
    {
        UseLanguage(code);
        IntakeGroup group = DefaultServerAnswers.INTAKE_GROUPS[0];
        Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default), [group with { Tasks = [group.Tasks[0] with { IsWaitingOnRequester = true }] }]);

        IRenderedComponent<IntakePage> page = Show();

        Assert.Equal(words, page.Find("#intake-waiting-21").TextContent.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Trim());
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Returned", "Returned: Needs a brief")]
    [InlineData("ar", "مُعادة", "أُعيدت: Needs a brief")]
    public void A_returned_task_is_marked_in_its_row_and_its_triage_shows_the_note(string code, string mark, string note)
    {
        UseLanguage(code);
        IntakeGroup group = DefaultServerAnswers.INTAKE_GROUPS[0];
        Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default), [group with { Tasks = [group.Tasks[0] with { ReturnNote = "Needs a brief" }] }]);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { AssigneeTeam = new AssigneeTeam(5, "Engineering"), ReturnNote = "Needs a brief", Triage = new TriageRights(CanTriage: true, CanClaim: true) });

        IRenderedComponent<IntakePage> page = Show();
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));

        Assert.Equal((mark, "Needs a brief"), (page.Find("#intake-returned-21").TextContent, page.Find("#intake-task-21 .intake-return-note").TextContent));
        Assert.Equal(note, pane.Find("#task-triage #triage-return-note").TextContent);
        AssertFitsAPhone(page);
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void A_task_named_in_the_address_opens_beside_the_Intake()
    {
        UseLanguage("en");
        Services.GetRequiredService<NavigationManager>().NavigateTo(IntakePage.PathOf(1, 21));

        IRenderedComponent<IntakePage> page = Show();

        Assert.Equal("Set up the rig", page.Find("#task-pane #task-name").GetAttribute("value"));
    }

    [Fact]
    public async Task A_change_in_a_listed_teams_Intake_reads_the_page_again()
    {
        UseLanguage("en");
        IRenderedComponent<IntakePage> page = Show();
        Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default),
        [
            DefaultServerAnswers.INTAKE_GROUPS[0],
            DefaultServerAnswers.INTAKE_GROUPS[1] with { Tasks = [new IntakeRow(22, "Review shots", default, null, null)] },
        ]);

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Intake, 2)));

        Assert.Equal("Review shots", page.Find("#intake-task-22 a").TextContent.Trim());
    }

    [Fact]
    public void An_Intake_of_no_team_says_the_team_is_not_found()
    {
        UseLanguage("en");

        IRenderedComponent<IntakePage> page = Render<IntakePage>(parameters => parameters.Add(intake => intake.TeamId, 99));

        Assert.Equal("This team does not exist.", page.Find("h1").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Huda Karim", "Omar Salem", "Design", "Requester", "Suggested assignee: Omar Salem")]
    [InlineData("ar", "Huda Karim", "Omar Salem", "Design", "طالب المهمة", "المُسنَد إليه المقترح: Omar Salem")]
    public void The_pane_offers_other_teams_and_their_people_and_names_who_asked(string code, string own, string elsewhere, string team, string requester, string suggested)
    {
        UseLanguage(code);
        PersonSummary omar = new(9, "Omar Salem", "omar@alnoor.example");
        Server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default),
            [new TeamChoice(5, "Engineering", [new PersonSummary(8, "Mona Al-Saud", "mona@alnoor.example"), new PersonSummary(7, "Huda Karim", "huda@alnoor.example")]), new TeamChoice(6, "Design", [omar])]);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { AssigneeTeam = new AssigneeTeam(5, "Engineering"), Requester = new PersonSummary(8, "Mona Al-Saud", "mona@alnoor.example"), SuggestedAssignee = omar });

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));

        Assert.Equal([own, "Mona Al-Saud", elsewhere], pane.OptionsOf("task-assignee").Skip(1));
        pane.Find("#task-assignee").Click();
        Assert.Equal(["Engineering", team], pane.FindAll("#task-assignee-options .picker-group").Select(group => group.TextContent.Trim()));
        Assert.Equal(["Engineering", team], pane.OptionsOf("task-team"));
        Assert.Equal("Mona Al-Saud", pane.Find("#task-requester").TextContent.Trim());
        Assert.Equal(requester, pane.Find(".task-property:has(#task-requester) h3").TextContent.Trim());
        Assert.Equal(suggested, pane.Find("#task-suggested").TextContent.Trim());
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Picking_a_person_of_another_team_or_a_team_sends_it()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default),
            [new TeamChoice(5, "Engineering", [new PersonSummary(9, "Omar Salem", "omar@alnoor.example")])]);
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));

        pane.Pick("task-assignee", 3);
        pane.Pick("task-team", 1);

        Assert.Equal([(9, 5), (null, 5)],
            Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default))
                .Select(sent => (sent.PersonId, sent.TeamId)));
    }

    [Theory]
    [InlineData("en", "Return to Intake", "Why are you returning it?")]
    [InlineData("ar", "إعادة إلى طلبات الفريق", "لماذا تعيدها؟")]
    public void The_assignee_returns_their_task_with_a_note(string code, string title, string question)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { CanReturn = true });
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));

        pane.Find("#task-actions-button").Click();
        Assert.Equal(title, pane.Find("#return-task-open").TextContent.Trim());
        Assert.Equal(question, pane.Find("label[for=return-note]").TextContent);
        pane.Find("#return-note").Change("Away next week");
        pane.Find("#return-task-form").Submit();

        ReturnTaskForm sent = Assert.Single(Server.Sent<ITaskService, ReturnTaskForm>(service => service.ReturnTaskAsync(default!, default)));
        Assert.Equal((21L, "Away next week"), (sent.TaskId, sent.Note));
    }

    [Theory]
    [InlineData("en", "Hand off", "Hand off to")]
    [InlineData("ar", "تسليم لفريق آخر", "التسليم إلى")]
    public void The_assignee_hands_their_task_off_to_another_team(string code, string title, string question)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default),
            [new TeamChoice(5, "Engineering", [])]);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { CanReturn = true });
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));

        pane.Find("#task-actions-button").Click();
        Assert.Equal(title, pane.Find("#hand-off-task-open").TextContent.Trim());
        Assert.Equal(question, pane.LabelOf("hand-off-team"));
        pane.Pick("hand-off-team", 0);
        pane.Find("#hand-off-task-form").Submit();

        SendToTeamForm sent = Assert.Single(Server.Sent<ITaskService, SendToTeamForm>(service => service.HandOffAsync(default!, default)));
        Assert.Equal((21L, 5L), (sent.TaskId, sent.TeamId));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Only_the_assignee_is_offered_a_hand_off(bool canReturn, bool canAssign)
    {
        UseLanguage("en");
        Server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default),
            [new TeamChoice(5, "Engineering", [])]);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { CanReturn = canReturn, CanAssign = canAssign });

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(open => open.TaskId, 21));

        pane.Find("#task-actions-button").Click();
        Assert.Equal(canReturn, pane.FindAll("#hand-off-task-open").Count == 1);
    }

    [Theory]
    [InlineData("en", "Request chain:", "handed the task off from Art to Engineering")]
    [InlineData("ar", "سلسلة الطلب:", "سلّم المهمة من فريق Art إلى فريق Engineering")]
    public void A_handed_off_task_shows_its_Request_chain_and_history(string code, string heading, string history)
    {
        UseLanguage(code);
        PersonSummary mona = new(8, "Mona Al-Saud", "mona@alnoor.example");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { RequestChain = [mona, new PersonSummary(9, "Omar Salem", "omar@alnoor.example")] });

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));
        IRenderedComponent<ActivitySentence> entry = Render<ActivitySentence>(parameters => parameters
            .Add(sentence => sentence.Entry, new ActivityView(mona.AsActor(), default, Domain.Activity.ActivityKind.HandedOff, "Art", "Engineering", null)));

        Assert.StartsWith(heading, pane.Find("#task-chain").TextContent.Trim());
        Assert.Equal(["Mona Al-Saud", "Omar Salem"], pane.FindAll("#task-chain li").Select(person => person.TextContent.Trim()));
        Assert.EndsWith(history, entry.Nodes.Aggregate(string.Empty, (text, node) => text + node.TextContent).Trim());
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Someone_who_is_not_the_assignee_is_offered_no_return()
    {
        UseLanguage("en");

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));

        pane.Find("#task-actions-button").Click();
        Assert.Empty(pane.FindAll("#return-task-open"));
    }

    [Fact]
    public void A_subtask_whose_parent_the_person_may_not_read_still_shows()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, long, TaskDetail>(service => service.GetTaskAsync(0, default),
            taskId => taskId == 41 ? DefaultServerAnswers.SKELETON_TASK_DETAIL with { ParentId = 999 } : throw new RefusedException(Refusal.UnknownTask));

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 41));

        Assert.Equal("Skeleton", pane.Find("#task-name").GetAttribute("value"));
        Assert.Empty(pane.FindAll("#subtask-of"));
        Assert.DoesNotContain(new LiveItem(LiveItemKind.Task, 999), _feed.Watching);
    }

    [Theory]
    [InlineData("en", "sent the task to Engineering's Intake", "returned the task to the Intake: Away")]
    [InlineData("ar", "أرسل المهمة إلى طلبات فريق Engineering", "أعاد المهمة إلى طلبات الفريق: Away")]
    public void The_history_tells_where_a_task_was_sent_and_why_it_came_back(string code, string sent, string returned)
    {
        UseLanguage(code);
        PersonSummary mona = new(8, "Mona Al-Saud", "mona@alnoor.example");

        IRenderedComponent<ActivitySentence> first = Render<ActivitySentence>(parameters => parameters
            .Add(sentence => sentence.Entry, new ActivityView(mona.AsActor(), default, Domain.Activity.ActivityKind.AssignedToTeam, null, "Engineering", null)));
        IRenderedComponent<ActivitySentence> second = Render<ActivitySentence>(parameters => parameters
            .Add(sentence => sentence.Entry, new ActivityView(mona.AsActor(), default, Domain.Activity.ActivityKind.ReturnedToIntake, null, "Away", null)));

        Assert.EndsWith(sent, first.Nodes.Aggregate(string.Empty, (text, node) => text + node.TextContent).Trim());
        Assert.EndsWith(returned, second.Nodes.Aggregate(string.Empty, (text, node) => text + node.TextContent).Trim());
    }

    [Theory]
    [InlineData("en", "Triage", "Claim", "Accept task", "Ask requester", "Forward", "Merge as duplicate", "Decline")]
    [InlineData("ar", "معالجة الطلب", "أتولاها", "قبول المهمة", "اسأل طالب المهمة", "تحويل إلى فريق آخر", "دمج كمهمة مكررة", "رفض الطلب")]
    public void The_pane_of_an_Intake_item_offers_the_triage_actions(string code, string title, string claim, string accept, string ask, string forward, string merge, string decline)
    {
        UseLanguage(code);

        IRenderedComponent<TaskPane> pane = ShowTriaged(new TriageRights(CanTriage: true, CanClaim: true));

        Assert.Equal(title, pane.Find("#task-triage h3").TextContent.Trim());
        Assert.Equal([accept, claim, ask, forward, merge, decline], pane.FindAll("#task-triage button[id$=-open], #claim-task, #forward-task, #merge-task").Select(button => button.TextContent.Trim()));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData(false, 10)]
    [InlineData(true, 20)]
    public void Accepting_offers_the_Requested_date_and_a_Repeat_copy_its_own_Due_date(bool isRepeatCopy, int day)
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with
        {
            Triage = new TriageRights(CanTriage: true, CanClaim: false),
            RequestedDate = new DateOnly(2026, 12, 10),
            DueDate = new DateOnly(2026, 12, 20),
            IsRepeatCopyInIntake = isRepeatCopy,
            SuggestedAssignee = new PersonSummary(7, "Huda Karim", "huda@alnoor.example"),
        });
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));

        pane.Find("#accept-task-form").Submit();

        AssignTaskForm sent = Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        Assert.Equal(new DateOnly(2026, 12, day), sent.DueDate);
    }

    [Theory]
    [InlineData("en", "Outside", "This request has no Requester to ask.", "Someone outside sent this request, so it has no Requester. Hasana tells them nothing: any answer is yours to send.")]
    [InlineData("ar", "خارجي", "ليس لهذا الطلب طالب مهمة تسأله.", "أرسل هذا الطلب شخص من الخارج، لذا ليس له طالب مهمة. لا يُبلغه Hasana بأي شيء، فالرد عليه يعود إليكم.")]
    public void An_Outside_request_is_marked_and_nobody_can_be_asked_until_it_has_a_Requester(string code, string outside, string nobody, string note)
    {
        UseLanguage(code);
        IntakeRow row = DefaultServerAnswers.INTAKE_GROUPS[0].Tasks[0] with { IsOutside = true };
        ShowRow(row with { Requester = null });
        TaskDetail detail = DefaultServerAnswers.SETUP_TASK_DETAIL with { AssigneeTeam = new AssigneeTeam(5, "Engineering"), IsOutside = true, Requester = null, Triage = new TriageRights(CanTriage: true, CanClaim: true) };
        ShowDetail(detail);

        IRenderedComponent<IntakePage> page = Show();
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));

        Assert.Equal(outside, page.Find("#intake-task-21 #intake-outside-21").TextContent);
        page.Find("#intake-actions-21-button").Click();
        Assert.Equal(note, pane.Find("#outside-note").TextContent);
        IElement asking = pane.Find("#ask-requester-open");
        Assert.Equal(("true", null, nobody), (asking.GetAttribute("aria-disabled"), asking.GetAttribute("commandfor"), asking.GetAttribute("title")));

        List<string> said = [];
        Services.GetRequiredService<IShortcuts>().Said += Hear;
        page.Find("#intake-ask-21").Click();
        pane.Find("#ask-requester-open").Click();
        Services.GetRequiredService<IShortcuts>().Said -= Hear;
        Assert.Equal([nobody, nobody], said);

        AssertFitsAPhone(page);
        AssertFitsAPhone(pane);

        ShowRow(row);
        ShowDetail(detail with { Requester = row.Requester });
        page = Show();
        pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));

        Assert.Single(page.FindAll("#intake-outside-21"));
        Assert.Equal(outside, pane.Find("#task-outside").TextContent);
        Assert.Empty(pane.FindAll("#outside-note"));
        Assert.False(pane.Find("#ask-requester-open").HasAttribute("aria-disabled"));

        void Hear(object? sender, string words) => said.Add(words);

        void ShowRow(IntakeRow shown) => Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default),
            [DefaultServerAnswers.INTAKE_GROUPS[0] with { Tasks = [shown], Members = [new MemberLoad(new PersonSummary(7, "Huda Karim", "huda@alnoor.example"), 4, 2, 1, 3)], MemberCapacity = 6, IsTriagedByReader = true }]);

        void ShowDetail(TaskDetail shown) => Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), shown);
    }

    [Fact]
    public async Task Each_triage_action_sends_what_was_answered()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = ShowTriaged(new TriageRights(CanTriage: true, CanClaim: true));

        pane.Find("#claim-task").Click();
        pane.Find("#ask-question").Change("Which hero?");
        pane.Find("#ask-requester-form").Submit();
        pane.Pick("forward-task", 0);
        pane.Find("#merge-task").Click();
        pane.Find("#merge-task-search").Input("rig");
        await pane.WaitForElement("#merge-task-option-0").ClickAsync();
        pane.Find("#decline-reason").Change("Out of scope");
        pane.Find("#decline-task-form").Submit();

        Assert.Equal(21, Assert.Single(Server.Sent<IIntakeService, long>(service => service.ClaimAsync(0, default))));
        AskRequesterForm question = Assert.Single(Server.Sent<IIntakeService, AskRequesterForm>(service => service.AskRequesterAsync(default!, default)));
        SendToTeamForm forwarded = Assert.Single(Server.Sent<IIntakeService, SendToTeamForm>(service => service.ForwardAsync(default!, default)));
        MergeDuplicateForm merged = Assert.Single(Server.Sent<IIntakeService, MergeDuplicateForm>(service => service.MergeAsync(default!, default)));
        DeclineForm declined = Assert.Single(Server.Sent<IIntakeService, DeclineForm>(service => service.DeclineAsync(default!, default)));
        Assert.Equal((21L, "Which hero?"), (question.TaskId, question.Question));
        Assert.Equal((21L, 5L), (forwarded.TaskId, forwarded.TeamId));
        Assert.Equal((21L, 31L), (merged.TaskId, merged.OriginalId));
        Assert.Equal((21L, "Out of scope"), (declined.TaskId, declined.Reason));
    }

    [Fact]
    public void A_refused_claim_says_why()
    {
        UseLanguage("en");
        Server.Refuse<IIntakeService>(service => service.ClaimAsync(0, default), Refusal.NotInIntake);
        IRenderedComponent<TaskPane> pane = ShowTriaged(new TriageRights(CanTriage: false, CanClaim: true));

        pane.Find("#claim-task").Click();

        Assert.Contains("The task no longer waits in an Intake.", pane.Markup);
        Assert.Empty(pane.FindAll("#decline-task-open"));
    }

    [Theory]
    [InlineData("en", "forwarded the task from Art to Engineering’s Intake", "declined the task: Out of scope", "merged this task as a duplicate into “Private task”")]
    [InlineData("ar", "حوّل المهمة من فريق Art إلى طلبات فريق Engineering", "رفض المهمة: Out of scope", "دمج هذه المهمة كمكررة في «مهمة خاصة»")]
    public void The_history_tells_how_a_task_was_triaged(string code, string forwarded, string declined, string merged)
    {
        UseLanguage(code);
        PersonSummary mona = new(8, "Mona Al-Saud", "mona@alnoor.example");

        IEnumerable<string> sentences = new[]
        {
            new ActivityView(mona.AsActor(), default, Domain.Activity.ActivityKind.Forwarded, "Art", "Engineering", null),
            new ActivityView(mona.AsActor(), default, Domain.Activity.ActivityKind.Declined, null, "Out of scope", null),
            new ActivityView(mona.AsActor(), default, Domain.Activity.ActivityKind.MergedInto, null, null, null),
        }.Select(entry => Render<ActivitySentence>(parameters => parameters.Add(sentence => sentence.Entry, entry))
            .Nodes.Aggregate(string.Empty, (text, node) => text + node.TextContent).Trim()).ToList();

        Assert.All(sentences.Zip([forwarded, declined, merged]), pair => Assert.EndsWith(pair.Second, pair.First));
    }

    private IRenderedComponent<TaskPane> ShowTriaged(TriageRights rights)
    {
        Server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default),
            [new TeamChoice(5, "Engineering", [])]);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Triage = rights, Requester = new PersonSummary(8, "Mona Al-Saud", "mona@alnoor.example") });
        return Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));
    }

    private void AnswerIntake(IntakeGroup group) => Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default), [group]);

    private static IntakeGroup TwoRequests() => DefaultServerAnswers.INTAKE_GROUPS[0] with
    {
        Tasks = [DefaultServerAnswers.INTAKE_GROUPS[0].Tasks[0], new IntakeRow(22, "Light the set", WorkStatus.ToDo, null, null)],
        Members = [new MemberLoad(new PersonSummary(7, "Huda Karim", "huda@alnoor.example"), 4, 2, 1, 3)],
        MemberCapacity = 6,
        IsTriagedByReader = true,
    };

    private static async Task TriageAsync(IRenderedComponent<IntakePage> page, string way)
    {
        switch (way)
        {
            case "assign" or "forward":
                page.Pick($"intake-{way}-21", 0);
                break;
            case "merge":
                page.Find("#intake-merge-21").Click();
                page.Find("#intake-merge-21-search").Input("rig");
                await page.WaitForElement("#intake-merge-21-option-0").ClickAsync();
                break;
            default:
                page.Find("#intake-actions-21-button").Click();
                page.Find("#intake-decline-21").Click();
                page.Find("#intake-decline-reason").Change("Out of scope");
                page.Find("#intake-decline-form").Submit();
                break;
        }
    }

    private static void OpenDialog(IRenderedComponent<IntakePage> page, string dialog)
    {
        if (dialog == "accept")
        {
            page.Pick("intake-assign-21", 0);
            page.Find("#intake-due-date").Click();
            page.Find("#intake-due-date-menu [data-date]").Click();
            return;
        }

        page.Find("#intake-actions-21-button").Click();
        page.Find($"#intake-{dialog}-21").Click();
        page.Find(dialog == "ask" ? "#intake-question" : "#intake-decline-reason").Change("Not ours");
    }

    /// <summary>Has the first request leave the Intake, as somebody else's change does.</summary>
    private Task TakeAsync(IRenderedComponent<IntakePage> page)
    {
        IntakeGroup group = TwoRequests();
        Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default), [group with { Tasks = [group.Tasks[1]] }]);
        return page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Intake, group.TeamId)));
    }

    private void AnswerTaken(string how)
    {
        if (how == "hidden")
            Server.Refuse<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), Refusal.UnknownTask);
        else
            AnswerTask(how == "claimed" ? TAKEN : WAITING with { AssigneeTeam = new AssigneeTeam(6, "Design") });
    }

    private void AnswerTask(TaskDetail task) => Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), task);

    /// <summary>What the person is told from now on.</summary>
    private List<string> Said()
    {
        List<string> said = [];
        Services.GetRequiredService<IShortcuts>().Said += Hear;
        return said;

        void Hear(object? sender, string words) => said.Add(words);
    }

    private void AnswerTwoRequests(bool isDueDateNeeded = false)
    {
        IntakeGroup group = TwoRequests();
        Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default), [group with { Tasks = [group.Tasks[0] with { IsDueDateNeeded = isDueDateNeeded }, group.Tasks[1]] }]);
        Server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default), [new TeamChoice(5, "Engineering", [])]);
    }

    /// <summary>Holds what triages a request <paramref name="way" />, and gives what refuses it.</summary>
    private Action<Exception> Hold(string way) => way switch
    {
        "assign" => Server.HoldNext<ITaskService, AssignmentChangeResult>(service => service.AssignTaskAsync(default!, default)).SetException,
        "forward" => Server.HoldNext<IIntakeService, AssignmentChangeResult>(service => service.ForwardAsync(default!, default)).SetException,
        "merge" => Server.HoldNext<IIntakeService, StatusChangeResult>(service => service.MergeAsync(default!, default)).SetException,
        _ => Server.HoldNext<IIntakeService, StatusChangeResult>(service => service.DeclineAsync(default!, default)).SetException,
    };

    private IRenderedComponent<IntakePage> Show() => Render<IntakePage>(parameters => parameters.Add(page => page.TeamId, 1));
}
