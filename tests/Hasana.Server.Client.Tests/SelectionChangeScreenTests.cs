using Bunit;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Selections;
using Hasana.Application.Settings;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What the bar of a Selection and dragging do to its tasks besides status, tags and deletion.</summary>
public sealed class SelectionChangeScreenTests : LocalisedContextBase
{
    private const long SECTION = 31;
    private const long LATER = 5;

    private static readonly DateOnly THURSDAY = new(2026, 12, 17);
    private static readonly SignedInPerson HUDA = new(1, "Huda Zaid", IsWorkspaceAdmin: false, HasLetterShortcuts: true);

    /// <summary>A project of 11 and 12 in no section, and 13 and 14 in Polish.</summary>
    private static readonly ProjectDetail LAUNCH = DefaultServerAnswers.LAUNCH_DETAIL with
    {
        Sections = [new SectionView(null, null, [Row(11), Row(12)]), new SectionView(SECTION, "Polish", [Row(13), Row(14)])],
    };

    private static readonly IReadOnlyList<Guid> TOKENS = [Guid.Parse("11111111-1111-1111-1111-111111111111"), Guid.Parse("22222222-2222-2222-2222-222222222222")];

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
    private readonly StubBrowserSelecting _mouse = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserDragging _dragging = new();

    public SelectionChangeScreenTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IBrowserSelecting>(_mouse);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IBrowserDocument>(new StubBrowserDocument());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), LAUNCH);
        Server.Answer<ISelectionService, IReadOnlyList<TeamChoice>>(service => service.GetAssigneesAsync(default!, default),
            [new TeamChoice(1, "Art", [new PersonSummary(1, "Huda Zaid", "Huda@example.com"), new PersonSummary(2, "Omar Salem", "Omar@example.com")]), new TeamChoice(2, "Engineering", [new PersonSummary(3, "Lina Haddad", "Lina@example.com")])]);
        Server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default), [new TeamChoice(1, "Art", []), new TeamChoice(2, "Engineering", [])]);
        DefaultServerAnswers.AnswerRights(Server, team => new TeamRights(null, team.Id == DefaultServerAnswers.ART ? TeamRight.WorkOnProjects : TeamRight.None));
        AnswerStanding(new SelectionStanding([], [], 0) { Links = [LinkOf(12), LinkOf(13)] });
    }

    [Theory]
    [InlineData("en", "Assignee", "Unassigned", "Teams")]
    [InlineData("ar", "المُسنَد إليه", "غير مُسنَد", "الفرق")]
    public async Task All_go_to_a_person_a_team_alone_or_nobody(string code, string label, string nobody, string teams)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = await SelectAsync();
        Assert.Equal(label, page.Find("#selection-assign").TextContent.Trim());

        await page.Find("#selection-assign").ClickAsync();
        Assert.Equal(["Art", "Engineering", teams], page.FindAll("#selection-assign-options .picker-group").Select(heading => heading.TextContent));
        Assert.Equal(6, page.FindAll("#selection-assign-options [role=option]").Count);
        Assert.Empty(page.FindAll("#selection-assign-options [aria-selected=true]"));
        AssertFitsAPhone(page);
        await PickAsync(page, "Lina Haddad");
        await page.Find("#selection-assign").ClickAsync();
        await PickAsync(page, "Engineering");
        await page.Find("#selection-assign").ClickAsync();
        await PickAsync(page, nobody);

        IReadOnlyList<SelectionAssignmentForm> sent = Server.Sent<ISelectionService, SelectionAssignmentForm>(service => service.AssignAsync(default!, default));
        Assert.Equal([(3, 2), (null, 2), (null, null)], sent.Select(form => (form.PersonId, form.TeamId)));
        Assert.All(sent, form => Assert.Equal([12L, 13L], form.TaskIds));
        Assert.All(Server.Sent<ISelectionService, IReadOnlyList<long>>(service => service.GetAssigneesAsync(default!, default)), taskIds => Assert.Equal([12L, 13L], taskIds));
        Assert.Equal(["task-12", "task-13"], _mouse.SelectedIds);
    }

    [Theory]
    [InlineData("en", "Needs a form", "Assign the tasks one by one.")]
    [InlineData("ar", "يحتاج إلى نموذج", "أسند المهام واحدة تلو الأخرى.")]
    public async Task A_team_that_requires_a_form_says_so_and_asks_to_assign_the_tasks_one_by_one(string code, string note, string advice)
    {
        UseLanguage(code);
        Server.Answer<ISelectionService, IReadOnlyList<TeamChoice>>(service => service.GetAssigneesAsync(default!, default),
            [new TeamChoice(1, "Art", []), new TeamChoice(2, "Engineering", []) { IsFormRequired = true }]);
        Server.Fault<ISelectionService>(service => service.AssignAsync(default!, default), new SelectionRefusedException([new BlockingTask(12, "Task 12", Refusal.FormRequiredOneByOne)]));
        IRenderedComponent<ProjectPage> page = await SelectAsync();

        await page.Find("#selection-assign").ClickAsync();
        Assert.Equal(note, Assert.Single(page.FindAll("#selection-assign-options .picker-item-note")).TextContent);
        await PickAsync(page, $"Engineering{note}");

        Assert.Equal(["selection-blocked"], _elements.OpenedDialogs);
        Assert.Contains(advice, page.Find("#selection-blocking").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task What_some_task_refuses_is_dimmed_and_names_it_without_asking_anything(string code)
    {
        UseLanguage(code);
        BlockingTask[] blocking = [new(12, "Task 12", Refusal.ProjectChangeNotAllowed)];
        AnswerStanding(new SelectionStanding(
            [new BlockedAction(SelectionAction.Assign, blocking), new BlockedAction(SelectionAction.ChangeDates, blocking), new BlockedAction(SelectionAction.AddToProject, blocking), new BlockedAction(SelectionAction.Decline, blocking)], [], 0)
        {
            Links = [LinkOf(12), LinkOf(13)],
            Projects = [new SelectionProject(LAUNCH.Id, blocking, blocking)],
        });
        IRenderedComponent<ProjectPage> page = await SelectAsync();

        foreach (string button in new[] { "assign-blocked", "changedates-blocked" })
        {
            Assert.Equal("true", page.Find($"#selection-{button}").GetAttribute("aria-disabled"));
            await page.Find($"#selection-{button}").ClickAsync();
        }

        foreach ((string menu, string item) in new[] { ("move", $"section-{SECTION}"), ("move", "add-to-project"), ("move", "remove-from-project"), ("more", "decline"), ("more", "changedates"), ("more", "clear-due-date") })
        {
            await OpenAsync(page, menu);
            Assert.Equal("true", page.Find($"#selection-{item}").GetAttribute("aria-disabled"));
            await page.Find($"#selection-{item}").ClickAsync();
        }

        Assert.Equal(Enumerable.Repeat("selection-blocked", 8), _elements.OpenedDialogs);
        Assert.Contains("Task 12", page.Find("#selection-blocking").TextContent, StringComparison.Ordinal);
        Assert.Empty(Server.CallsTo<ISelectionService>(service => service.MoveAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "Dates changed on 2 tasks")]
    [InlineData("ar", "تغيّرت تواريخ مهمتين")]
    public async Task A_Due_date_goes_on_all_with_one_Undo_and_one_question_for_the_reason(string code, string words)
    {
        UseLanguage(code);
        Guid token = Guid.NewGuid();
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), new OrganisationSettings { DueDateReasonPresets = ["Scope grew"] });
        Server.Answer<ISelectionService, SelectionDatesResult>(service => service.ChangeDatesAsync(default!, default),
            new SelectionDatesResult(2) { UndoToken = token, UndoExpiresAt = _clock.GetUtcNow().AddMinutes(5), IsDueDateLater = true, Shifted = [new ShiftedTask(40, "Ink", new DateMove(THURSDAY, THURSDAY.AddDays(1)), default)] });
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<ProjectPage> page = await SelectAsync();

        await page.Find("#selection-due-date").ClickAsync();
        await page.Find("[data-date='2026-12-17']").ClickAsync();

        SelectionDatesForm sent = Assert.Single(Server.Sent<ISelectionService, SelectionDatesForm>(service => service.ChangeDatesAsync(default!, default)));
        Assert.Equal((THURSDAY, null, true), (sent.Due!.Date!.Value, sent.Start, sent.IsNoticeHeld));
        Assert.Equal([12L, 13L], sent.TaskIds);
        Assert.Equal(words, message.Find("#undo-message [role=status]").TextContent.Trim());
        Assert.Contains("Ink", message.Find("#date-undo-shifted").TextContent, StringComparison.Ordinal);
        Assert.Single(message.FindAll("#date-undo-reason-form"));
        AssertFitsAPhone(message);

        await message.Find("#undo-button").ClickAsync();
        Assert.Equal(token, Assert.Single(Server.Sent<ITaskUndoService, Guid>(service => service.UndoAsync(default, default))));
    }

    [Theory]
    [InlineData("en", WorkStatus.Done, false, "2 tasks marked complete", "1 subtask is still open")]
    [InlineData("ar", WorkStatus.Done, false, "حُدّدت مهمتان كمكتملتين", "ما زالت مهمة فرعية واحدة مفتوحة")]
    [InlineData("en", WorkStatus.ToDo, true, "2 tasks reopened", null)]
    [InlineData("ar", WorkStatus.ToDo, true, "أُعيد فتح مهمتين", null)]
    [InlineData("en", WorkStatus.ToDo, false, "2 tasks marked not started", null)]
    [InlineData("ar", WorkStatus.ToDo, false, "حُدّدت مهمتان كغير مبدوءتين", null)]
    [InlineData("ar", WorkStatus.InProgress, false, "حُدّدت مهمتان كقيد التنفيذ", null)]
    [InlineData("en", WorkStatus.Rejected, false, "2 requests declined", null)]
    [InlineData("ar", WorkStatus.Rejected, false, "رُفض طلبان", null)]
    public async Task A_status_goes_on_all_with_one_Undo(string code, WorkStatus status, bool isEachClosedBefore, string words, string? open)
    {
        UseLanguage(code);
        AnswerStatus(new SelectionStatusResult(2) { UndoTokens = TOKENS, IsEachClosedBefore = isEachClosedBefore, OpenSubtaskCount = open is null ? 0 : 1 });
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();

        await GiveAsync(await SelectAsync(), status);

        Assert.Contains(words, message.Find("#undo-message [role=status]").TextContent, StringComparison.Ordinal);
        Assert.Equal(open, message.FindAll("#undo-open-subtasks").SingleOrDefault()?.TextContent);
        Assert.Empty(message.FindAll("#undo-kept"));
        AssertFitsAPhone(message);
        await message.Find("#undo-button").ClickAsync();
        Assert.Equal(TOKENS, Assert.Single(Server.Sent<ITaskUndoService, IReadOnlyList<Guid>>(service => service.UndoEachAsync(default!, default))));
        Assert.Empty(message.FindAll("#undo-message"));
    }

    [Theory]
    [InlineData("en", "1 task stays completed: it has no Undo", "1 task could not be put back and stays as it is")]
    [InlineData("ar", "تبقى مهمة واحدة مكتملة، إذ لا يمكن التراجع عنها", "تعذّرت إعادة مهمة واحدة، فبقيت كما هي")]
    public async Task Tasks_that_stay_completed_are_told_before_and_after_the_Undo(string code, string kept, string left)
    {
        UseLanguage(code);
        AnswerStatus(new SelectionStatusResult(3) { UndoTokens = TOKENS });
        Server.Answer<ITaskUndoService, int>(service => service.UndoEachAsync(default!, default), 1);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        await GiveAsync(await SelectAsync(), WorkStatus.Done);
        Assert.Equal(kept, message.Find("#undo-kept").TextContent);

        await message.Find("#undo-button").ClickAsync();

        message.WaitForAssertion(() => Assert.Contains(left, message.Find("#undo-message [role=status]").TextContent, StringComparison.Ordinal));
        Assert.Empty(message.FindAll("#undo-button"));
        AssertFitsAPhone(message);
    }

    [Fact]
    public async Task When_no_task_could_be_put_back_the_rows_show_them_completed_again()
    {
        AnswerStatus(new SelectionStatusResult(2) { UndoTokens = TOKENS });
        Server.Answer<ITaskUndoService, int>(service => service.UndoEachAsync(default!, default), 2);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<ProjectPage> page = await SelectAsync();
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            LAUNCH with { Sections = [new SectionView(null, null, [Row(11), Row(12) with { Status = WorkStatus.Done }]), new SectionView(SECTION, "Polish", [Row(13) with { Status = WorkStatus.Done }, Row(14)])] });
        await GiveAsync(page, WorkStatus.Done);

        await message.Find("#undo-button").ClickAsync();

        page.WaitForAssertion(() => Assert.Contains("task-done", page.Find("#task-12").ClassList));
        Assert.Contains("2 tasks could not be put back", message.Find("#undo-message [role=status]").TextContent, StringComparison.Ordinal);
        Assert.Empty(message.FindAll("[role=alert]"));
    }

    [Fact]
    public async Task An_offer_for_a_Selection_that_closes_by_itself_closes_every_change()
    {
        AnswerStatus(new SelectionStatusResult(2) { UndoTokens = TOKENS });
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        await GiveAsync(await SelectAsync(), WorkStatus.Rejected);
        Assert.True(Assert.Single(Server.Sent<ISelectionService, SelectionDeclineForm>(service => service.DeclineAsync(default!, default))).IsNoticeHeld);

        _clock.Advance(TimeSpan.FromSeconds(10));

        message.WaitForAssertion(() => Assert.Equal(TOKENS, Assert.Single(Server.Sent<ITaskUndoService, IReadOnlyList<Guid>>(service => service.CloseEachAsync(default!, default)))));
        Assert.Empty(message.FindAll("#undo-message"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Start_and_Requested_dates_are_asked_for_and_a_Due_date_is_cleared(string code)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = await SelectAsync();
        await OpenAsync(page, "more");
        await page.Find("#selection-changedates").ClickAsync();
        await page.Find("#selection-form-startdate-form").SubmitAsync();
        Assert.Single(page.FindAll("#selection-form-startdate-form [role=alert]"));
        await page.Find("#selection-startdate").ClickAsync();
        await page.Find("[data-date='2026-12-17']").ClickAsync();
        Assert.Empty(page.FindAll("#selection-form-startdate-form [role=alert]"));
        await page.Find("#selection-form-startdate-form").SubmitAsync();
        await OpenAsync(page, "more");
        await page.Find("#selection-setrequesteddate").ClickAsync();
        await page.Find("#selection-requesteddate").ClickAsync();
        await page.Find("[data-date='2026-12-18']").ClickAsync();
        await page.Find("#selection-form-requesteddate-form").SubmitAsync();
        await OpenAsync(page, "more");
        await page.Find("#selection-clear-due-date").ClickAsync();

        IReadOnlyList<SelectionDatesForm> dates = Server.Sent<ISelectionService, SelectionDatesForm>(service => service.ChangeDatesAsync(default!, default));
        Assert.Equal(2, dates.Count);
        Assert.Equal((null, THURSDAY), (dates[0].Due, dates[0].Start!.Date!.Value));
        Assert.Equal((null, null), (dates[1].Due!.Date, dates[1].Start));
        SelectionRequestedDateForm requested = Assert.Single(Server.Sent<ISelectionService, SelectionRequestedDateForm>(service => service.SetRequestedDateAsync(default!, default)));
        Assert.Equal(THURSDAY.AddDays(1), requested.Date);
        Assert.Equal([12L, 13L], requested.TaskIds);
        Assert.Equal(["selection-form-startdate", "selection-form-requesteddate"], _elements.OpenedDialogs);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Choose a value, or clear it on every task.", "Clear on every task")]
    [InlineData("ar", "اختر قيمة، أو امسحها من كل المهام.", "مسح من كل المهام")]
    public async Task A_date_or_a_field_left_empty_is_not_saved_and_only_Clear_clears_it(string code, string refusal, string clear)
    {
        UseLanguage(code);
        AnswerStanding(new SelectionStanding([], [], 0)
        {
            Links = [LinkOf(12), LinkOf(13)],
            Fields = [new SelectionField("Launch", new CustomFieldSummary(8, "Client", CustomFieldKind.Text, []))],
        });
        IRenderedComponent<ProjectPage> page = await SelectAsync();

        foreach ((string item, string form, string button) in new[]
                 {
                     ("changedates", "startdate", "startdate"), ("setrequesteddate", "requesteddate", "requesteddate"), ("field-8", "field", "field"),
                 })
        {
            await OpenAsync(page, "more");
            await page.Find($"#selection-{item}").ClickAsync();
            await page.Find($"#selection-form-{form}-form").SubmitAsync();
            Assert.Contains(refusal, page.Find($"#selection-form-{form}-form").TextContent, StringComparison.Ordinal);
            Assert.DoesNotContain($"selection-form-{form}", _elements.ClosedDialogs);

            Assert.Equal(clear, page.Find($"#selection-{button}-empty").TextContent);
            await page.Find($"#selection-{button}-empty").ClickAsync();
            await page.Find($"#selection-form-{form}-form").SubmitAsync();
            Assert.Contains($"selection-form-{form}", _elements.ClosedDialogs);
        }

        SelectionDatesForm dates = Assert.Single(Server.Sent<ISelectionService, SelectionDatesForm>(service => service.ChangeDatesAsync(default!, default)));
        Assert.Equal((null, null), (dates.Due, dates.Start!.Date));
        Assert.Null(Assert.Single(Server.Sent<ISelectionService, SelectionRequestedDateForm>(service => service.SetRequestedDateAsync(default!, default))).Date);
        Assert.Equal(string.Empty, Assert.Single(Server.Sent<ISelectionService, SelectionFieldForm>(service => service.SetFieldValueAsync(default!, default))).Text);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Choose the project the task goes in.")]
    [InlineData("ar", "اختر المشروع الذي توضع فيه المهمة.")]
    public async Task Adding_to_no_project_asks_for_one_beside_the_choice(string code, string refusal)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = await SelectAsync();
        await OpenAsync(page, "move");
        await page.Find("#selection-add-to-project").ClickAsync();

        await page.Find("#selection-form-project-form").SubmitAsync();

        Assert.Equal(refusal, page.Find("#selection-project-refusal").TextContent);
        Assert.Empty(Server.CallsTo<ISelectionService>(service => service.AddToProjectAsync(default!, default)));
        Assert.DoesNotContain("selection-form-project", _elements.ClosedDialogs);
    }

    [Fact]
    public async Task Only_the_projects_the_person_may_work_on_are_offered()
    {
        IRenderedComponent<ProjectPage> page = await SelectAsync();
        await OpenAsync(page, "move");
        await page.Find("#selection-add-to-project").ClickAsync();

        Assert.Equal([DefaultServerAnswers.PROJECTS[0].Name], page.OptionsOf("selection-project"));
    }

    [Theory]
    [InlineData("en", "Move to section", "No section", "Fields of Launch")]
    [InlineData("ar", "نقل إلى قسم", "بلا قسم", "حقول Launch")]
    public async Task All_move_to_a_section_join_and_leave_a_project_and_get_a_field_they_share(string code, string heading, string none, string fieldsOf)
    {
        UseLanguage(code);
        CustomFieldSummary size = new(7, "Size", CustomFieldKind.Dropdown, [new CustomFieldOptionSummary(71, "Small"), new CustomFieldOptionSummary(72, "Large")]);
        AnswerStanding(new SelectionStanding([], [], 0) { Links = [LinkOf(12), LinkOf(13)], Fields = [new SelectionField("Launch", size)] });
        IRenderedComponent<ProjectPage> page = await SelectAsync();
        await OpenAsync(page, "move");
        Assert.Equal(heading, page.Find("#selection-sections-heading").TextContent);
        Assert.Equal([none, "Polish"], page.FindAll("[aria-labelledby=selection-sections-heading] button").Select(button => button.TextContent.Trim()));
        await page.Find($"#selection-section-{SECTION}").ClickAsync();
        await OpenAsync(page, "move");
        await page.Find("#selection-remove-from-project").ClickAsync();
        await OpenAsync(page, "move");
        await page.Find("#selection-add-to-project").ClickAsync();
        page.Pick("selection-project", 0);
        await page.Find("#selection-form-project-form").SubmitAsync();
        await OpenAsync(page, "more");
        Assert.Contains(fieldsOf, page.Find("#selection-more-menu").TextContent, StringComparison.Ordinal);
        await page.Find("#selection-field-7").ClickAsync();
        await page.Find("#selection-field-value").ChangeAsync("2");
        await page.Find("#selection-form-field-form").SubmitAsync();

        SelectionMoveForm moved = Assert.Single(Server.Sent<ISelectionService, SelectionMoveForm>(service => service.MoveAsync(default!, default)));
        Assert.Equal((LAUNCH.Id, SECTION, false), (moved.ProjectId, moved.SectionId, moved.IsDropped));
        Assert.Equal(LAUNCH.Id, Assert.Single(Server.Sent<ISelectionService, SelectionProjectForm>(service => service.RemoveFromProjectAsync(default!, default))).ProjectId);
        Assert.Equal(DefaultServerAnswers.PROJECTS[0].Id, Assert.Single(Server.Sent<ISelectionService, SelectionHomeForm>(service => service.AddToProjectAsync(default!, default))).ProjectId);
        SelectionFieldForm answer = Assert.Single(Server.Sent<ISelectionService, SelectionFieldForm>(service => service.SetFieldValueAsync(default!, default)));
        Assert.Equal((7, 72), (answer.FieldId, answer.OptionId));
        Assert.Equal([12L, 13L], answer.TaskIds);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task All_get_a_duration_typed_as_hours_and_minutes(string code)
    {
        UseLanguage(code);
        AnswerStanding(new SelectionStanding([], [], 0) { Links = [LinkOf(12), LinkOf(13)], Fields = [new SelectionField("Launch", new CustomFieldSummary(9, "Effort", CustomFieldKind.Duration, []))] });
        IRenderedComponent<ProjectPage> page = await SelectAsync();
        await OpenAsync(page, "more");
        await page.Find("#selection-field-9").ClickAsync();
        await page.Find("#selection-field-value").ChangeAsync("1h 30m");
        await page.Find("#selection-form-field-form").SubmitAsync();

        SelectionFieldForm answer = Assert.Single(Server.Sent<ISelectionService, SelectionFieldForm>(service => service.SetFieldValueAsync(default!, default)));
        Assert.Equal((9, 5400), (answer.FieldId, answer.Seconds));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Requests_are_triaged_together_and_what_no_task_allows_is_not_offered(string code)
    {
        UseLanguage(code);
        BlockingTask[] all = [new(21, "Set up the rig", Refusal.NotTheAssignee)];
        AnswerStanding(new SelectionStanding([new BlockedAction(SelectionAction.HandOff, [new(21, "Set up the rig", Refusal.HandOffNotAllowed)]), new BlockedAction(SelectionAction.ReturnToIntake, all)], [], 0) { Links = [LinkOf(21)] });
        IRenderedComponent<IntakePage> page = Render<IntakePage>(parameters => parameters.Add(intake => intake.TeamId, 1));
        await _mouse.ToggleAsync("intake-task-21");
        await OpenAsync(page, "more");
        Assert.Empty(page.FindAll("#selection-handoff, #selection-returntointake"));

        await page.Find("#selection-forward").ClickAsync();
        page.Pick("selection-forward-team", 1);
        await page.Find("#selection-form-forward-form").SubmitAsync();
        await OpenAsync(page, "more");
        await page.Find("#selection-claim").ClickAsync();
        await OpenAsync(page, "more");
        await page.Find("#selection-decline").ClickAsync();
        await page.Find("#selection-decline-reason").ChangeAsync("Not this year");
        await page.Find("#selection-form-decline-form").SubmitAsync();

        Assert.Equal(2, Assert.Single(Server.Sent<ISelectionService, SelectionTeamForm>(service => service.ForwardAsync(default!, default))).TeamId);
        Assert.Equal([21L], Assert.Single(Server.Sent<ISelectionService, SelectionClaimForm>(service => service.ClaimAsync(default!, default))).TaskIds);
        Assert.Equal("Not this year", Assert.Single(Server.Sent<ISelectionService, SelectionDeclineForm>(service => service.DeclineAsync(default!, default))).Reason);
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Tasks_are_returned_with_one_note_and_handed_off(string code)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = await SelectAsync();
        await OpenAsync(page, "more");
        await page.Find("#selection-returntointake").ClickAsync();
        await page.Find("#selection-return-note").ChangeAsync("We lack the brief");
        await page.Find("#selection-form-returntointake-form").SubmitAsync();
        await OpenAsync(page, "more");
        await page.Find("#selection-handoff").ClickAsync();
        page.Pick("selection-hand-off-team", 1);
        await page.Find("#selection-form-handoff-form").SubmitAsync();

        Assert.Equal("We lack the brief", Assert.Single(Server.Sent<ISelectionService, SelectionReturnForm>(service => service.ReturnToIntakeAsync(default!, default))).Note);
        Assert.Equal(2, Assert.Single(Server.Sent<ISelectionService, SelectionTeamForm>(service => service.HandOffAsync(default!, default))).TeamId);
    }

    [Fact]
    public async Task A_form_refused_meanwhile_closes_names_the_tasks_and_keeps_what_was_typed()
    {
        Server.Fault<ISelectionService>(service => service.DeclineAsync(default!, default), new SelectionRefusedException([new BlockingTask(12, "Task 12", Refusal.NotInIntake)]));
        IRenderedComponent<ProjectPage> page = await SelectAsync();
        await OpenAsync(page, "more");
        await page.Find("#selection-decline").ClickAsync();
        await page.Find("#selection-decline-reason").ChangeAsync("Not this year");

        await page.Find("#selection-form-decline-form").SubmitAsync();

        Assert.Equal(["selection-form-decline"], _elements.ClosedDialogs);
        Assert.Equal(["selection-form-decline", "selection-blocked"], _elements.OpenedDialogs);
        Assert.Contains("Task 12", page.Find("#selection-blocking").TextContent, StringComparison.Ordinal);
        Assert.Equal("Not this year", page.Find("#selection-decline-reason").GetAttribute("value") ?? page.Find("#selection-decline-reason").TextContent);
    }

    [Theory]
    [InlineData("list", "task-")]
    [InlineData("board", "board-task-")]
    public async Task Dragging_one_of_a_Selection_drags_all_beside_a_task_that_stays(string view, string prefix)
    {
        IRenderedComponent<ProjectPage> page = ShowProject(view);
        await _mouse.ToggleAsync($"{prefix}11", $"{prefix}13");

        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(11, SECTION, 1)));
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(11, SECTION, 3)));
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(12, SECTION, 1)));

        IReadOnlyList<SelectionMoveForm> sent = Server.Sent<ISelectionService, SelectionMoveForm>(service => service.MoveAsync(default!, default));
        Assert.Equal([(SECTION, 14L, false), (SECTION, 14L, true)], sent.Select(form => (form.SectionId, form.NeighbourId, form.IsAfterNeighbour)));
        Assert.All(sent, form => Assert.Equal([11L, 13L], form.TaskIds));
        Assert.All(sent, form => Assert.True(form.IsDropped));
        MoveTaskForm alone = Assert.Single(Server.Sent<ITaskHomeService, MoveTaskForm>(service => service.MoveTaskAsync(default!, default)));
        Assert.Equal((12, 13, false), (alone.TaskId, alone.NeighbourId, alone.IsAfterNeighbour));
    }

    [Fact]
    public async Task A_drag_that_a_task_refuses_names_it()
    {
        Server.Fault<ISelectionService>(service => service.MoveAsync(default!, default), new SelectionRefusedException([new BlockingTask(12, "Task 12", Refusal.InheritsProject)]));
        IRenderedComponent<ProjectPage> page = await SelectAsync();

        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(13, null, 1)));

        Assert.Equal(["selection-blocked"], _elements.OpenedDialogs);
        Assert.Contains("Task 12", page.Find("#selection-blocking").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "list", "my-task-", "Recently assigned")]
    [InlineData("ar", "board", "my-card-", "المسندة حديثًا")]
    public async Task My_Tasks_move_together_by_the_menu_and_by_dragging(string code, string view, string prefix, string recently)
    {
        UseLanguage(code);
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default),
            new MyTasks([MyTaskLists.Group(Mine(11), Mine(12)), MyTaskLists.Group(Mine(13), Mine(14)) with { SectionId = LATER, Name = "Later" }]));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"{MyTasksPage.ROUTE}?view={view}");
        IRenderedComponent<MyTasksPage> page = RenderSignedIn<MyTasksPage>(HUDA);
        await _mouse.ToggleAsync($"{prefix}11", $"{prefix}13");
        await OpenAsync(page, "move");
        Assert.Equal([recently, "Later"], page.FindAll("[aria-labelledby=selection-sections-heading] button").Select(button => button.TextContent.Trim()));
        Assert.Empty(page.FindAll("#selection-remove-from-project"));

        await page.Find($"#selection-section-{LATER}").ClickAsync();
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(11, LATER, 1)));
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(13, LATER, 2)));

        IReadOnlyList<SelectionMyTasksMoveForm> sent = Server.Sent<ISelectionService, SelectionMyTasksMoveForm>(service => service.MoveMyTasksAsync(default!, default));
        Assert.Equal([(LATER, false, null), (LATER, true, 14L), (LATER, true, null)], sent.Select(form => (form.SectionId, form.IsDropped, form.BeforeTaskId)));
        Assert.All(sent, form => Assert.Equal([11L, 13L], form.TaskIds));

        static MyTaskRow Mine(long id) => new(Row(id), null, true);
    }

    private static TaskRow Row(long id) => new(id, $"Task {id}", WorkStatus.ToDo, 0);

    private static SelectedTaskLink LinkOf(long id) => new(id, $"Task {id}", $"/projects/1?task={id}") { ProjectId = LAUNCH.Id };

    private static Task PickAsync(IRenderedComponent<IComponent> page, string words) =>
        page.FindAll("#selection-assign-options button").Last(option => option.TextContent.Trim() == words).ClickAsync();

    private static Task OpenAsync(IRenderedComponent<IComponent> page, string menu) => page.Find($"#selection-{menu}-button").ClickAsync();

    private void AnswerStanding(SelectionStanding standing) => Server.Answer<ISelectionService, SelectionStanding>(service => service.GetStandingAsync(default!, default), standing);

    private void AnswerStatus(SelectionStatusResult result)
    {
        Server.Answer<ISelectionService, SelectionStatusResult>(service => service.SetStatusAsync(default!, default), result);
        Server.Answer<ISelectionService, SelectionStatusResult>(service => service.DeclineAsync(default!, default), result);
    }

    /// <summary>Gives the selected tasks <paramref name="status" /> from the bar.</summary>
    private static async Task GiveAsync(IRenderedComponent<ProjectPage> page, WorkStatus status)
    {
        if (status != WorkStatus.Done)
            await OpenAsync(page, "more");

        await page.Find(status switch { WorkStatus.Done => "#selection-complete", WorkStatus.ToDo => "#selection-settodo", WorkStatus.InProgress => "#selection-setinprogress", _ => "#selection-decline" }).ClickAsync();
        if (status != WorkStatus.Rejected)
            return;

        await page.Find("#selection-decline-reason").ChangeAsync("Not this year");
        await page.Find("#selection-form-decline-form").SubmitAsync();
    }

    /// <summary>Shows the project and selects 12 and 13.</summary>
    private async Task<IRenderedComponent<ProjectPage>> SelectAsync()
    {
        IRenderedComponent<ProjectPage> page = ShowProject("list");
        await _mouse.ToggleAsync("task-12", "task-13");
        return page;
    }

    private IRenderedComponent<ProjectPage> ShowProject(string view)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/projects/{LAUNCH.Id}?view={view}");
        return Render<ProjectPage>(parameters => parameters
            .Add(page => page.ProjectId, LAUNCH.Id)
            .AddCascadingValue(HUDA)
            .AddCascadingValue(new WorkingCalendar(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), _clock)));
    }
}
