using Bunit;
using Hasana.Application.Intake;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Tests.Extensions;
using Hasana.Server.Client.Undo;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class StatusUndoScreenTests : LocalisedContextBase
{
    private const string RIG = "Set up the rig";

    private static readonly Guid TOKEN = Guid.Parse("44444444-4444-4444-4444-444444444444");

    public StatusUndoScreenTests()
    {
        ComponentFactories.AddStub<ProjectFields>();
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Services.AddSingleton<IBrowserDocument>(new StubBrowserDocument());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<ITaskService, TaskStatusForm, StatusChangeResult>(service => service.SetStatusAsync(default!, default),
            form => new StatusChangeResult { UndoToken = TOKEN, Status = form.Status });
        Server.Answer<IIntakeService, StatusChangeResult>(service => service.DeclineAsync(default!, default),
            new StatusChangeResult { UndoToken = TOKEN, Status = WorkStatus.Rejected });
    }

    [Theory]
    [InlineData("en", WorkStatus.InProgress, WorkStatus.Done, "Marked complete")]
    [InlineData("ar", WorkStatus.InProgress, WorkStatus.Done, "حُدّدت المهمة كمكتملة")]
    [InlineData("en", WorkStatus.Done, WorkStatus.ToDo, "Reopened")]
    [InlineData("ar", WorkStatus.Done, WorkStatus.ToDo, "أُعيد فتح المهمة")]
    public void The_checkbox_of_a_project_list_offers_Undo_which_sends_the_token(string code, WorkStatus from, WorkStatus to, string headline)
    {
        UseLanguage(code);
        AnswerProject(from);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<ProjectPage> page = ShowProject();

        page.Find("#task-21 .check-circle").Click();

        Assert.Equal(to, AssertOffered(message, headline));
        Assert.Contains(RIG, message.Find("#undo-message [role=status]").TextContent);
        message.Find("#undo-button").Click();
        message.WaitForAssertion(() => Assert.Empty(message.FindAll("#undo-message")));
        Assert.Equal(TOKEN, Assert.Single(Server.Sent<ITaskUndoService, Guid>(service => service.UndoAsync(default, default))));
    }

    [Theory]
    [InlineData("en", WorkStatus.ToDo, WorkStatus.InProgress, "Marked in progress")]
    [InlineData("ar", WorkStatus.ToDo, WorkStatus.InProgress, "حُدّدت المهمة كقيد التنفيذ")]
    [InlineData("en", WorkStatus.InProgress, WorkStatus.ToDo, "Marked not started")]
    [InlineData("ar", WorkStatus.InProgress, WorkStatus.ToDo, "حُدّدت المهمة كغير مبدوءة")]
    public async Task Starting_and_stopping_a_task_offer_Undo_before_the_server_answers_and_after(string code, WorkStatus from, WorkStatus to, string headline)
    {
        UseLanguage(code);
        TaskCompletionSource<StatusChangeResult> changing = Server.Hold<ITaskService, StatusChangeResult>(service => service.SetStatusAsync(default!, default));
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();

        Task sending = message.InvokeAsync(() => Services.GetRequiredService<IUndoOffers>().SetStatusAsync(Services.GetRequiredService<ITaskService>(), new StatusRequest(21, RIG, to, 0) { Before = from }));
        Assert.Equal(to, AssertOffered(message, headline));

        changing.SetResult(new StatusChangeResult { UndoToken = TOKEN, Status = to, StatusBefore = from });
        await sending;
        Assert.Equal(to, AssertOffered(message, headline));
        await message.Find("#undo-button").ClickAsync();
        Assert.Equal(TOKEN, Assert.Single(Server.Sent<ITaskUndoService, Guid>(service => service.UndoAsync(default, default))));
    }

    [Fact]
    public async Task Undo_pressed_while_the_change_is_on_its_way_shows_the_task_open_at_once_and_is_sent_once()
    {
        UseLanguage("en");
        AnswerProject(WorkStatus.InProgress);
        TaskCompletionSource<StatusChangeResult> changing = Server.Hold<ITaskService, StatusChangeResult>(service => service.SetStatusAsync(default!, default));
        TaskCompletionSource<object?> undoing = Server.Hold<ITaskUndoService>(service => service.UndoAsync(default, default));
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<ProjectPage> page = ShowProject();
        page.Find("#task-21 .check-circle").Click();
        Assert.Contains("task-done", page.Find("#task-21").ClassList);

        Task pressing = message.WaitForElement("#undo-button").ClickAsync();

        page.WaitForAssertion(() => Assert.DoesNotContain("task-done", page.Find("#task-21").ClassList));
        Assert.Empty(message.FindAll("#undo-message"));
        Assert.Empty(Server.CallsTo<ITaskUndoService>(service => service.UndoAsync(default, default)));

        changing.SetResult(new StatusChangeResult { UndoToken = TOKEN, Status = WorkStatus.Done });
        message.WaitForAssertion(() => Assert.Equal(TOKEN, Assert.Single(Server.Sent<ITaskUndoService, Guid>(service => service.UndoAsync(default, default)))));
        Assert.DoesNotContain("task-done", page.Find("#task-21").ClassList);
        undoing.SetResult(null);
        await pressing;
        page.WaitForAssertion(() => Assert.DoesNotContain("task-done", page.Find("#task-21").ClassList));
    }

    [Fact]
    public async Task A_refused_Undo_shows_the_task_completed_again_and_says_why()
    {
        UseLanguage("en");
        AnswerProject(WorkStatus.InProgress);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<ProjectPage> page = ShowProject();
        AnswerProject(WorkStatus.Done);
        page.Find("#task-21 .check-circle").Click();
        TaskCompletionSource<object?> undoing = Server.Hold<ITaskUndoService>(service => service.UndoAsync(default, default));
        Task pressing = message.WaitForElement("#undo-button").ClickAsync();
        page.WaitForAssertion(() => Assert.DoesNotContain("task-done", page.Find("#task-21").ClassList));

        undoing.SetException(new RefusedException(Refusal.UndoExpired));
        await pressing;

        page.WaitForAssertion(() => Assert.Contains("task-done", page.Find("#task-21").ClassList));
        message.WaitForAssertion(() => Assert.NotEmpty(message.FindAll("#undo-message [role=alert]")));
    }

    [Theory]
    [InlineData("en", "Marked complete")]
    [InlineData("ar", "حُدّدت المهمة كمكتملة")]
    public void The_checkbox_of_a_board_card_offers_Undo(string code, string headline)
    {
        UseLanguage(code);
        AnswerProject(WorkStatus.InProgress);
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH));
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();

        ShowProject().Find("#board-task-21 .check-circle").Click();

        Assert.Equal(WorkStatus.Done, AssertOffered(message, headline));
    }

    [Theory]
    [InlineData("en", "Marked complete")]
    [InlineData("ar", "حُدّدت المهمة كمكتملة")]
    public void The_checkbox_of_a_My_Tasks_row_offers_Undo(string code, string headline)
    {
        UseLanguage(code);
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default),
            MyTaskLists.Of(new MyTaskRow(new TaskRow(21, RIG, WorkStatus.InProgress, 0), null, true)));
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();

        ShowMyTasks().Find("#my-task-21 .check-circle").Click();

        Assert.Equal(WorkStatus.Done, AssertOffered(message, headline));
    }

    [Theory]
    [InlineData("en", "Marked complete")]
    [InlineData("ar", "حُدّدت المهمة كمكتملة")]
    public void The_Task_pane_and_its_subtasks_offer_Undo(string code, string headline)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { SubtaskSections = [new SectionView(null, null, [new TaskRow(42, "Skin weights", WorkStatus.ToDo, 0)])] });
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, DefaultServerAnswers.SETUP_TASK));

        pane.Find("#subtask-check-42").Click();

        Assert.Equal(WorkStatus.Done, AssertOffered(message, headline));
        Assert.Contains("Skin weights", message.Find("#undo-message [role=status]").TextContent);

        pane.Find("#pane-complete").Click();

        message.WaitForAssertion(() => Assert.Contains(DefaultServerAnswers.SETUP_TASK_DETAIL.Name, message.Find("#undo-message [role=status]").TextContent));
        Assert.Contains(headline, message.Find("#undo-message [role=status]").TextContent);
        Assert.Equal(TOKEN, Assert.Single(Server.Sent<ITaskUndoService, Guid>(service => service.CloseAsync(default, default))));
    }

    [Theory]
    [InlineData("en", "Declined")]
    [InlineData("ar", "رُفض الطلب")]
    public void Declining_from_the_Task_pane_offers_Undo(string code, string headline)
    {
        UseLanguage(code);
        TaskDetail waiting = DefaultServerAnswers.BARE_TASK_DETAIL with { Name = RIG, Triage = new TriageRights(CanTriage: true, CanClaim: false) };
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<TaskTriage> triage = Render<TaskTriage>(parameters => parameters
            .Add(component => component.Detail, waiting)
            .Add(component => component.Changes, waiting.Shown())
            .Add(component => component.Teams, []));

        triage.Find("#decline-reason").Change("Out of scope");
        triage.Find("#decline-task-form").Submit();

        AssertDeclineOffered(message, headline);
    }

    [Theory]
    [InlineData("en", "Declined")]
    [InlineData("ar", "رُفض الطلب")]
    public void Declining_from_an_Intake_card_offers_Undo(string code, string headline)
    {
        UseLanguage(code);
        PersonSummary mona = new(8, "Mona Al-Saud", "mona@alnoor.example");
        IntakeGroup group = new(1, "Art", [new IntakeRow(21, RIG, WorkStatus.ToDo, mona, null)], [], [new MemberLoad(mona, 1, 0, 0, 0)], 6) { IsTriagedByReader = true };
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<IntakeTriage> triage = Render<IntakeTriage>(parameters => parameters
            .Add(component => component.Groups, [group])
            .Add(component => component.Change, change => change.Send())
            .Add(component => component.LinkOf, id => $"/tasks/{id}"));

        triage.Find("#intake-actions-21-button").Click();
        triage.Find("#intake-decline-21").Click();
        triage.Find("#intake-decline-reason").Change("Out of scope");
        triage.Find("#intake-decline-form").Submit();

        AssertDeclineOffered(message, headline);
    }

    [Theory]
    [InlineData("en", 1, "1 subtask is still open")]
    [InlineData("en", 3, "3 subtasks are still open")]
    [InlineData("ar", 2, "ما زالت مهمتان فرعيتان مفتوحتين")]
    [InlineData("ar", 3, "ما زالت 3 مهام فرعية مفتوحة")]
    public void Completing_a_task_tells_how_many_subtasks_stay_open(string code, int count, string words)
    {
        UseLanguage(code);
        AnswerProject(WorkStatus.InProgress);
        Server.Answer<ITaskService, StatusChangeResult>(service => service.SetStatusAsync(default!, default), new StatusChangeResult { UndoToken = TOKEN, Status = WorkStatus.Done, OpenSubtaskCount = count });
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();

        ShowProject().Find("#task-21 .check-circle").Click();

        message.WaitForAssertion(() => Assert.Equal(words, message.Find("#undo-open-subtasks").TextContent));
        Assert.Single(message.FindAll("#undo-button"));
        AssertFitsAPhone(message);
    }

    [Theory]
    [InlineData("en", true, "Marked complete.", "Next one: 19 Jan")]
    [InlineData("ar", true, "حُدّدت المهمة كمكتملة.", "التالية: 19 يناير")]
    [InlineData("en", false, "Marked complete.", "Next one: 19 Jan")]
    public void Completing_a_repeating_task_leads_to_its_next_copy_without_Undo(string code, bool isInPane, string headline, string next)
    {
        const string path = "/projects/1?task=77";
        UseLanguage(code);
        AnswerProject(WorkStatus.InProgress);
        Server.Answer<ITaskService, StatusChangeResult>(service => service.SetStatusAsync(default!, default),
            new StatusChangeResult { Status = WorkStatus.Done, StatusBefore = WorkStatus.InProgress, NextCopy = new NextCopy(new DateOnly(2027, 1, 19)) { Path = path } });
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();

        if (isInPane)
            Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, DefaultServerAnswers.SETUP_TASK)).Find("#pane-complete").Click();
        else
            ShowProject().Find("#task-21 .check-circle").Click();

        message.WaitForAssertion(() => Assert.Contains(next, message.Find("#undo-next-copy").TextContent, StringComparison.Ordinal));
        Assert.Equal(path, message.Find("#undo-next-copy").GetAttribute("href"));
        Assert.Contains(headline, message.Find("#undo-message [role=status]").TextContent, StringComparison.Ordinal);
        Assert.Empty(message.FindAll("#undo-button"));
        AssertFitsAPhone(message);

        message.Find("#undo-next-copy").FocusIn(new FocusEventArgs());
        message.Find("#undo-next-copy").Click();
        message.WaitForAssertion(() => Assert.Empty(message.FindAll("#undo-message")));
    }

    [Fact]
    public async Task A_change_without_a_token_offers_nothing_and_a_refused_Undo_says_why()
    {
        UseLanguage("en");
        AnswerProject(WorkStatus.InProgress);
        Server.Answer<ITaskService, StatusChangeResult>(service => service.SetStatusAsync(default!, default), StatusChangeResult.NONE);
        Server.Refuse<ITaskUndoService>(service => service.UndoAsync(default, default), Refusal.UndoChangedSince);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<ProjectPage> page = ShowProject();

        page.Find("#task-21 .check-circle").Click();
        page.WaitForAssertion(() => Assert.Single(Server.CallsTo<ITaskService>(service => service.SetStatusAsync(default!, default))));
        Assert.Empty(message.FindAll("#undo-message"));

        Server.Answer<ITaskService, StatusChangeResult>(service => service.SetStatusAsync(default!, default), new StatusChangeResult { UndoToken = TOKEN, Status = WorkStatus.Done });
        page.Find("#task-21 .check-circle").Click();
        await message.WaitForElement("#undo-button").ClickAsync();

        message.WaitForAssertion(() => Assert.Single(message.FindAll("#undo-message [role=alert]")));
    }

    /// <summary>The status sent, once the message offers to undo it with its notices held.</summary>
    private WorkStatus AssertOffered(IRenderedComponent<UndoMessage> message, string headline)
    {
        message.WaitForAssertion(() => Assert.Contains(headline, message.Find("#undo-message [role=status]").TextContent));
        Assert.Single(message.FindAll("#undo-button"));
        TaskStatusForm sent = Assert.Single(Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)));
        Assert.True(sent.IsNoticeHeld);
        return sent.Status;
    }

    private void AssertDeclineOffered(IRenderedComponent<UndoMessage> message, string headline)
    {
        message.WaitForAssertion(() => Assert.Contains(headline, message.Find("#undo-message [role=status]").TextContent));
        Assert.Contains(RIG, message.Find("#undo-message [role=status]").TextContent);
        Assert.Single(message.FindAll("#undo-button"));
        Assert.True(Assert.Single(Server.Sent<IIntakeService, DeclineForm>(service => service.DeclineAsync(default!, default))).IsNoticeHeld);
    }

    private void AnswerProject(WorkStatus status) =>
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [new SectionView(null, null, [new TaskRow(21, RIG, status, 0)])] });

    private IRenderedComponent<ProjectPage> ShowProject() =>
        Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));

    private IRenderedComponent<MyTasksPage> ShowMyTasks() => RenderSignedIn<MyTasksPage>(new SignedInPerson(1, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true));
}
