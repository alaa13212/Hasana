using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Decisions;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Shortcuts;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What the Task pane puts first: whatever waits for the person looking at it.</summary>
public sealed class TaskPaneAttentionTests : LocalisedContextBase
{
    private static readonly DateTimeOffset ASKED = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly StubChangeFeed _changes = new();

    public TaskPaneAttentionTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IChangeFeed>(_changes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_pending_review_leads_the_pane_and_only_calls_on_the_person_it_waits_for(bool canAnswer)
    {
        UseLanguage("en");
        PersonSummary sara = DefaultServerAnswers.SARA;
        DeliverableView deliverable = new(5, string.Empty, false, ApprovalRule.All, ReviewOutcome.Pending, false, 0, 1, [new ReviewerView(sara)], [sara], [new ReviewRoundView(1, sara, ASKED, [], [], 1)], CanAnswer: canAnswer);

        Answer(DefaultServerAnswers.SETUP_TASK_DETAIL with { Status = WorkStatus.InReview, Review = new WorkReviewView(ReviewOutcome.Pending, false, [deliverable]) });

        IRenderedComponent<TaskPane> pane = AssertCallsOn("#task-review", canAnswer);
        Assert.Single(pane.FindAll("#task-review ~ .task-properties"));

        Answer(DefaultServerAnswers.SETUP_TASK_DETAIL with { Status = WorkStatus.InProgress, Review = new WorkReviewView(ReviewOutcome.Pending, false, [deliverable with { CanAnswer = false }]) });
        await AssertStepsBackAsync(pane, "#task-review");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_decision_leads_the_pane_only_for_the_person_it_waits_for(bool canAnswer)
    {
        UseLanguage("en");
        PersonSummary sara = DefaultServerAnswers.SARA;
        DecisionRoundView round = new(1, sara, sara, "Ship?", string.Empty, new(new DateOnly(2026, 12, 3), 2), [], ASKED, null, string.Empty);

        Answer(DefaultServerAnswers.SETUP_TASK_DETAIL with { DecisionRequests = [new DecisionRequestView(7, 1, true, true, true, false, [round], CanAnswer: canAnswer)] });

        IRenderedComponent<TaskPane> pane = AssertLeads(canAnswer ? "#task-decisions" : "#task-other-decisions", canAnswer);

        Answer(DefaultServerAnswers.SETUP_TASK_DETAIL with { DecisionRequests = [new DecisionRequestView(7, 1, true, true, true, false, [round])] });
        await AssertStepsBackAsync(pane, "#task-other-decisions");
        Assert.Empty(pane.FindAll("#task-decisions"));
    }

    [Theory]
    [InlineData("en", "This task is completed through its review.")]
    [InlineData("ar", "تُنجَز هذه المهمة من خلال مراجعتها.")]
    public void A_task_that_cannot_be_completed_says_why_where_completing_it_would_be(string code, string reason)
    {
        UseLanguage(code);
        DeliverableView deliverable = new(5, string.Empty, false, ApprovalRule.All, ReviewOutcome.Pending, false, 0, 1, [], [DefaultServerAnswers.OMAR], [new ReviewRoundView(1, DefaultServerAnswers.OMAR, ASKED, [])], IsPending: true);
        Answer(DefaultServerAnswers.SETUP_TASK_DETAIL with { Status = WorkStatus.InReview, Review = new WorkReviewView(ReviewOutcome.Pending, false, [deliverable]), CompletionRefusal = Refusal.ReviewOrDecisionOpen });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Empty(pane.FindAll("#pane-complete"));
        IElement completeReason = pane.Find(".task-pane-actions #pane-complete-reason");
        Assert.Equal(reason, completeReason.TextContent.Trim());
        Assert.Contains("pane-complete-reason", completeReason.ClassList);
        Assert.Single(pane.FindAll(".task-pane-actions > #pane-complete-reason + .request-approval"));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Triage_leads_the_pane_and_completing_the_task_waits_in_the_menu()
    {
        UseLanguage("en");
        Answer(DefaultServerAnswers.SETUP_TASK_DETAIL with { Triage = new TriageRights(CanTriage: true, CanClaim: true) });

        IRenderedComponent<TaskPane> pane = AssertLeads("#task-triage", true);

        Assert.Contains("btn-primary", pane.Find("#accept-task-open").ClassList);
        Assert.Empty(pane.FindAll("#pane-complete"));
        pane.Find("#task-actions-button").Click();
        Assert.Single(pane.FindAll("#pane-complete"));
    }

    [Theory]
    [InlineData("en", "Nobody can be assigned in this team, so forward the task to another one.")]
    [InlineData("ar", "لا يوجد من تُسنَد إليه المهمة في هذا الفريق، فحوّلها إلى فريق آخر.")]
    public void An_Intake_with_nobody_to_accept_for_says_so_and_offers_to_forward_first(string code, string note)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), []);
        Server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default), [new TeamChoice(5, "Engineering", [])]);
        Answer(DefaultServerAnswers.SETUP_TASK_DETAIL with { Triage = new TriageRights(CanTriage: true, CanClaim: false) });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(note, pane.Find("#triage-no-people").TextContent.Trim());
        Assert.Empty(pane.FindAll("#accept-task-open"));
        Assert.Contains("btn-primary", pane.Find("#forward-task > .btn").ClassList);
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "claimed", "The task is no longer in the Intake. \u2068Omar Said\u2069 has it now.")]
    [InlineData("ar", "claimed", "لم تعد المهمة في طلبات الفريق، وهي الآن لدى \u2068Omar Said\u2069.")]
    [InlineData("en", "forwarded", "The task is no longer in the Intake. \u2068Art\u2069 has it now.")]
    [InlineData("en", "declined", "The task no longer waits in an Intake.")]
    [InlineData("ar", "declined", "لم تعد المهمة في طلبات الفريق.")]
    [InlineData("en", "hidden", "The task no longer waits in an Intake.")]
    [InlineData("en", "right lost", "Only the team’s lead and Dispatchers triage its Intake.")]
    [InlineData("en", "only claimable", "Only the team’s lead and Dispatchers triage its Intake.")]
    public async Task A_decline_being_typed_goes_with_a_message_when_the_request_leaves_the_Intake(string code, string how, string message)
    {
        UseLanguage(code);
        TaskDetail waiting = Waiting();
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#decline-task-open").Click();
        pane.Find("#decline-reason").Change("Not ours");

        TaskDetail left = waiting with { Triage = default };
        Answer(how switch
        {
            "claimed" => left with { Assignee = PersonSummary.Named(9, "Omar Said") },
            "forwarded" => left with { AssigneeTeam = new AssigneeTeam(6, "Art") },
            "declined" => left with { Status = WorkStatus.Rejected },
            "only claimable" => left with { Triage = new TriageRights(CanTriage: false, CanClaim: true) },
            _ => left,
        });
        if (how == "hidden")
            Server.Refuse<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), Refusal.UnknownTask);

        Assert.Equal([message], await SaidAsync(pane));
        Assert.Empty(pane.FindAll("#decline-task"));
    }

    [Fact]
    public async Task A_claim_after_the_right_to_triage_was_lost_says_nothing_of_the_dialog_that_went()
    {
        UseLanguage("en");
        TaskDetail waiting = Waiting();
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#decline-task-open").Click();
        Answer(waiting with { Triage = new TriageRights(CanTriage: false, CanClaim: true) });
        Assert.Single(await SaidAsync(pane));

        Answer(waiting with { Triage = default, Assignee = PersonSummary.Named(9, "Omar Said") });

        Assert.Empty(await SaidAsync(pane));
    }

    [Fact]
    public async Task A_request_that_leaves_the_Intake_while_no_dialog_is_open_says_nothing()
    {
        UseLanguage("en");
        TaskDetail waiting = Waiting();
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#decline-task-open").Click();
        pane.Find("#decline-task").TriggerEvent("onclose", EventArgs.Empty);

        Answer(waiting with { Triage = default, Assignee = PersonSummary.Named(9, "Omar Said") });

        Assert.Empty(await SaidAsync(pane));
    }

    /// <summary>A task that waits for triage in the Intake of a team.</summary>
    private TaskDetail Waiting()
    {
        TaskDetail waiting = DefaultServerAnswers.SETUP_TASK_DETAIL with { Assignee = null, AssigneeTeam = new AssigneeTeam(5, "Engineering"), Triage = new TriageRights(CanTriage: true, CanClaim: true) };
        Answer(waiting);
        return waiting;
    }

    /// <summary>What the person is told as the task is read again.</summary>
    private async Task<IReadOnlyList<string>> SaidAsync(IRenderedComponent<TaskPane> pane)
    {
        List<string> said = [];
        IShortcuts shortcuts = Services.GetRequiredService<IShortcuts>();
        shortcuts.Said += Hear;
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, DefaultServerAnswers.SETUP_TASK)));
        shortcuts.Said -= Hear;
        return said;

        void Hear(object? sender, string words) => said.Add(words);
    }

    /// <summary>Checks that <paramref name="section" /> comes before the properties when it <paramref name="isAwaited" />, and after them otherwise.</summary>
    private IRenderedComponent<TaskPane> AssertLeads(string section, bool isAwaited)
    {
        IRenderedComponent<TaskPane> pane = AssertCallsOn(section, isAwaited);

        Assert.Equal(isAwaited, pane.FindAll(".pane-attention, .task-properties")[0].Id == section.TrimStart('#'));
        return pane;
    }

    /// <summary>Checks that <paramref name="section" /> is marked as the person's own to act on when it <paramref name="isAwaited" />, and stands back as a card otherwise.</summary>
    private IRenderedComponent<TaskPane> AssertCallsOn(string section, bool isAwaited)
    {
        IRenderedComponent<TaskPane> pane = Show();

        IElement shown = Assert.Single(pane.FindAll(section));
        Assert.Equal(isAwaited, shown.ClassList.Contains("pane-attention"));
        Assert.Equal(isAwaited, pane.FindAll("#request-approval-open").Count == 0);
        AssertFitsAPhone(pane);
        return pane;
    }

    /// <summary>Checks that <paramref name="section" /> goes back below the properties when the task is read again.</summary>
    private async Task AssertStepsBackAsync(IRenderedComponent<TaskPane> pane, string section)
    {
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, DefaultServerAnswers.SETUP_TASK)));

        Assert.Single(pane.FindAll($".task-properties ~ {section}"));
        Assert.Empty(pane.FindAll(".pane-attention"));
    }

    private void Answer(TaskDetail task) => Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), task);

    private IRenderedComponent<TaskPane> Show() =>
        WaitUntilEditable(Render<TaskPane>(parameters => parameters
            .Add(pane => pane.TaskId, DefaultServerAnswers.SETUP_TASK)
            .AddCascadingValue(new SignedInPerson(DefaultServerAnswers.SARA.Id, DefaultServerAnswers.SARA.Name, false, HasLetterShortcuts: true))));
}
