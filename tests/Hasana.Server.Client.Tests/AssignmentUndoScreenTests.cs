using Bunit;
using Hasana.Application.Intake;
using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class AssignmentUndoScreenTests : LocalisedContextBase
{
    private static readonly Guid TOKEN = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    public AssignmentUndoScreenTests()
    {
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DefaultServerAnswers.POSTED));
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Services.AddSingleton<IBrowserDocument>(new StubBrowserDocument());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Server.Answer<ITaskService, AssignmentChangeResult>(service => service.AssignTaskAsync(default!, default),
            new AssignmentChangeResult { UndoToken = TOKEN, AssigneeName = MONA.Name, TeamName = "Art" });
    }

    [Theory]
    [InlineData("en", "Assigned to Mona Al-Saud")]
    [InlineData("ar", "مسندة إلى Mona Al-Saud")]
    public void Assigning_from_the_Task_pane_holds_notices_and_offers_Undo(string code, string headline)
    {
        UseLanguage(code);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, DefaultServerAnswers.SETUP_TASK));
        pane.WaitForElement("#task-assignee");

        pane.Pick("task-assignee", 1);

        AssignTaskForm sent = Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        Assert.True(sent.IsNoticeHeld);
        message.WaitForAssertion(() => Assert.Contains(headline, message.Find("#undo-message [role=status]").TextContent));
        Assert.Single(message.FindAll("#undo-button"));
    }

    [Theory]
    [InlineData("en", "Assigned to Mona Al-Saud")]
    [InlineData("ar", "مسندة إلى Mona Al-Saud")]
    public void Accepting_from_triage_holds_notices_and_offers_Undo(string code, string headline)
    {
        UseLanguage(code);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<TaskTriage> triage = ShowTriage();
        triage.Find("#accept-task-form").Submit();

        AssignTaskForm sent = Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        Assert.True(sent.IsNoticeHeld);
        message.WaitForAssertion(() => Assert.Contains(headline, message.Find("#undo-message [role=status]").TextContent));
    }

    [Theory]
    [InlineData("en", "9 dec - 11 dec")]
    [InlineData("ar", "9 ديسمبر - 11 ديسمبر")]
    public void Accepting_from_triage_takes_the_range_typed_with_it(string code, string typed)
    {
        UseLanguage(code);
        IRenderedComponent<TaskTriage> triage = ShowTriage();

        triage.Find("#accept-due-date").Click();
        triage.Find("#accept-due-date-end").Input(typed);
        triage.Find("#accept-due-date-end").KeyDown("Enter");
        triage.Find("#accept-task-form").Submit();

        AssignTaskForm sent = Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        Assert.Equal((new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 11)), (sent.StartDate, sent.DueDate));
    }

    [Theory]
    [InlineData("en", "Assigned to Mona Al-Saud")]
    [InlineData("ar", "مسندة إلى Mona Al-Saud")]
    public void Assigning_from_an_Intake_card_holds_notices_and_offers_Undo(string code, string headline)
    {
        UseLanguage(code);
        IntakeGroup group = new(1, "Art", [new IntakeRow(21, "Set up the rig", WorkStatus.ToDo, MONA, null)], [],
            [new MemberLoad(MONA, 1, 0, 0, 0)], 6)
        { IsTriagedByReader = true };
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<IntakeTriage> triage = Render<IntakeTriage>(parameters => parameters
            .Add(component => component.Groups, [group])
            .Add(component => component.Change, change => change.Send())
            .Add(component => component.LinkOf, id => $"/tasks/{id}"));
        triage.WaitForElement("#intake-assign-21");

        triage.Pick("intake-assign-21", 0);

        AssignTaskForm sent = Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        Assert.True(sent.IsNoticeHeld);
        message.WaitForAssertion(() => Assert.Contains(headline, message.Find("#undo-message [role=status]").TextContent));
    }

    private IRenderedComponent<TaskTriage> ShowTriage()
    {
        TaskDetail waiting = DefaultServerAnswers.BARE_TASK_DETAIL with
        {
            Name = "Rig the hero",
            AssigneeTeam = new AssigneeTeam(1, "Art"),
            RequestedDate = new DateOnly(2026, 12, 20),
            SuggestedAssignee = MONA,
            Triage = new TriageRights(CanTriage: true, CanClaim: false),
        };
        IRenderedComponent<TaskTriage> triage = Render<TaskTriage>(parameters => parameters
            .Add(component => component.Detail, waiting)
            .Add(component => component.Changes, waiting.Shown())
            .Add(component => component.Teams, []));
        triage.WaitForElement("#accept-task-form");
        return triage;
    }
}
