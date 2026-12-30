using Bunit;
using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>What the open task says of whose step comes next.</summary>
public sealed class TaskMoveTests : LocalisedContextBase
{
    private static readonly PersonSummary OMAR = new(9, "Omar Salem", "omar@alnoor.example");
    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    [Theory]
    [InlineData("en", "Your move")]
    [InlineData("ar", "دورك")]
    public void The_assignee_reads_that_the_move_is_theirs(string code, string yours)
    {
        UseLanguage(code);

        IRenderedComponent<TaskMove> move = Show(DefaultServerAnswers.BARE_TASK_DETAIL with { Assignee = OMAR, Status = WorkStatus.InProgress }, OMAR.Id);

        Assert.Equal(yours, move.Find("#task-move.is-yours").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Omar Salem’s move")]
    [InlineData("ar", "الدور على Omar Salem")]
    public void Anyone_else_reads_who_has_the_move(string code, string theirs)
    {
        UseLanguage(code);

        IRenderedComponent<TaskMove> move = Show(DefaultServerAnswers.BARE_TASK_DETAIL with { Assignee = OMAR, Status = WorkStatus.InProgress }, OMAR.Id + 1);

        Assert.Equal(theirs, move.Find("#task-move").TextContent.Trim());
        Assert.Empty(move.FindAll(".is-yours"));
    }

    [Fact]
    public void A_task_that_waits_on_another_names_it_even_to_its_assignee()
    {
        UseLanguage("en");
        DependencyView blocking = new(22, "Lobby mockups", DependencyType.FinishToStart, true, true);

        IRenderedComponent<TaskMove> move = Show(
            DefaultServerAnswers.BARE_TASK_DETAIL with { Assignee = OMAR, Status = WorkStatus.ToDo, Dependencies = new TaskDependencies([blocking], [], 1) }, OMAR.Id);

        Assert.Equal("Blocked by Lobby mockups", move.Find("#task-move.is-blocked").TextContent.Trim());
    }

    [Theory]
    [InlineData(WorkStatus.Done)]
    [InlineData(WorkStatus.InReview)]
    public void Nobody_has_the_move_on_a_task_that_is_closed_or_in_review(WorkStatus status)
    {
        UseLanguage("en");

        IRenderedComponent<TaskMove> move = Show(DefaultServerAnswers.BARE_TASK_DETAIL with { Assignee = OMAR, Status = status }, OMAR.Id);

        Assert.Empty(move.FindAll("#task-move"));
    }

    [Theory]
    [InlineData("en", WorkStatus.ChangesRequested, true, "Your move", "Omar Salem’s move")]
    [InlineData("ar", WorkStatus.ChangesRequested, true, "دورك", "الدور على Omar Salem")]
    [InlineData("en", WorkStatus.ChangesRequested, false, "Your move", "Mona Al-Saud’s move")]
    [InlineData("ar", WorkStatus.ReviewRejected, false, "دورك", "الدور على Mona Al-Saud")]
    [InlineData("en", WorkStatus.ReviewRejected, true, "Your move", "Omar Salem’s move")]
    public void Work_sent_back_is_the_move_of_its_assignee_or_else_of_the_Author_and_of_no_other_editor(string code, WorkStatus status, bool isAssigned, string yours, string theirs)
    {
        UseLanguage(code);
        ReviewOutcome outcome = status == WorkStatus.ReviewRejected ? ReviewOutcome.Rejected : ReviewOutcome.ChangesRequested;
        TaskDetail detail = Reviewed(Deliverable(outcome) with { CanResubmit = true }) with { Status = status, Assignee = isAssigned ? OMAR : null, Requester = DefaultServerAnswers.SARA };

        Assert.Equal(yours, Show(detail, isAssigned ? OMAR.Id : MONA.Id).Find("#task-move.is-yours").TextContent.Trim());
        IRenderedComponent<TaskMove> other = Show(detail, DefaultServerAnswers.SARA.Id);
        Assert.Equal(theirs, other.Find("#task-move").TextContent.Trim());
        Assert.Empty(other.FindAll(".is-yours"));
    }

    [Fact]
    public void Work_that_could_be_submitted_again_but_was_not_sent_back_is_nobodys_move()
    {
        UseLanguage("en");
        DeliverableView approved = Deliverable(ReviewOutcome.Approved) with { CanResubmit = true };
        DeliverableView waiting = Deliverable(ReviewOutcome.Pending) with { Id = 6, IsPending = true, WaitingOn = [DefaultServerAnswers.SARA] };
        TaskDetail inReview = Reviewed(approved, waiting) with { Status = WorkStatus.InReview, Assignee = OMAR };
        TaskDetail cancelled = Reviewed(Deliverable(ReviewOutcome.Pending) with { CanResubmit = true, IsOver = true }) with { Status = WorkStatus.InProgress };

        Assert.Empty(Show(inReview, OMAR.Id).FindAll("#task-move"));
        Assert.Empty(Show(cancelled, MONA.Id).FindAll("#task-move"));
    }

    [Fact]
    public void A_late_verdict_that_stays_possible_is_not_the_reviewers_move()
    {
        UseLanguage("en");
        TaskDetail detail = Reviewed(Deliverable(ReviewOutcome.ChangesRequested) with { CanAnswer = true }) with { Status = WorkStatus.ChangesRequested, Assignee = OMAR };

        Assert.Empty(Show(detail, DefaultServerAnswers.SARA.Id).FindAll(".is-yours"));
    }

    [Theory]
    [InlineData("en", "Your move", "Mona Al-Saud’s move")]
    [InlineData("ar", "دورك", "الدور على Mona Al-Saud")]
    public void A_review_nobody_is_asked_to_answer_is_its_Authors_move(string code, string yours, string theirs)
    {
        UseLanguage(code);
        TaskDetail detail = Reviewed(Deliverable(ReviewOutcome.Pending) with { IsPending = true }) with { Status = WorkStatus.InReview, Assignee = OMAR };

        Assert.Equal(yours, Show(detail, MONA.Id).Find("#task-move.is-yours").TextContent.Trim());
        Assert.Equal(theirs, Show(detail, OMAR.Id).Find("#task-move").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Your move", "Mona Al-Saud’s move")]
    [InlineData("ar", "دورك", "الدور على Mona Al-Saud")]
    public void A_question_to_the_Requester_is_their_move_and_not_the_triagers(string code, string yours, string theirs)
    {
        UseLanguage(code);
        TaskDetail detail = DefaultServerAnswers.BARE_TASK_DETAIL with
        {
            Status = WorkStatus.ToDo,
            Requester = MONA,
            AssigneeTeam = new AssigneeTeam(5, "Engineering"),
            IsWaitingOnRequester = true,
            Triage = new TriageRights(CanTriage: true, CanClaim: true),
        };

        Assert.Equal(yours, Show(detail with { Triage = default }, MONA.Id).Find("#task-move.is-yours").TextContent.Trim());
        Assert.Equal(theirs, Show(detail, OMAR.Id).Find("#task-move").TextContent.Trim());
        Assert.NotEmpty(Show(detail with { IsWaitingOnRequester = false }, OMAR.Id).FindAll("#task-move.is-yours"));
    }

    private static DeliverableView Deliverable(ReviewOutcome outcome) =>
        new(5, string.Empty, false, ApprovalRule.All, outcome, false, 0, 1, [], [], [new ReviewRoundView(1, MONA, DefaultServerAnswers.POSTED, [])]);

    private static TaskDetail Reviewed(params DeliverableView[] deliverables) =>
        DefaultServerAnswers.BARE_TASK_DETAIL with { CanEdit = true, Review = new WorkReviewView(deliverables[^1].Outcome, false, deliverables, CanChange: true) };

    private IRenderedComponent<TaskMove> Show(TaskDetail detail, long readerId) => Render<TaskMove>(parameters => parameters
        .Add(move => move.Detail, detail)
        .AddCascadingValue(new SignedInPerson(readerId, "Reader", false, HasLetterShortcuts: true)));
}
