using AngleSharp.Dom;
using Bunit;
using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>What a card says of how far its task's review is, and of the reader's own move.</summary>
public sealed class TaskCardTests : LocalisedContextBase
{
    private static readonly PersonSummary SARA = new(7, "Sara Nasser", "sara@alnoor.example");

    private static readonly TaskRow TASK = new(21, "Set up the rig", WorkStatus.InReview, 0, SARA) { ReviewProgress = new ReviewProgress(1, 2) };

    [Theory]
    [InlineData("en", "1 of 2 deliverables approved")]
    [InlineData("ar", "اعتُمد 1 من أصل 2 من المُخرَجات")]
    public void A_review_of_several_deliverables_shows_how_many_are_approved_above_the_footer(string code, string words)
    {
        UseLanguage(code);

        IRenderedComponent<TaskCard> card = Show(TASK);

        IElement strip = card.Find(".card-review");
        Assert.Single(card.FindAll(".card-review + .card-facts"));
        Assert.Equal((words, words, "1/2"), (strip.GetAttribute("title"), strip.QuerySelector(".sr-only")!.TextContent, strip.QuerySelector("span[aria-hidden=true]")!.TextContent));
        Assert.Equal(("1", "2"), (strip.QuerySelector("progress")!.GetAttribute("value"), strip.QuerySelector("progress")!.GetAttribute("max")));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    public void A_task_without_a_review_of_several_deliverables_shows_no_progress(int approved, int needed) =>
        Assert.Empty(Show(TASK with { ReviewProgress = new ReviewProgress(approved, needed) }).FindAll(".card-review"));

    [Theory]
    [InlineData("en", "Your move", "In review")]
    [InlineData("ar", "دورك", "قيد المراجعة")]
    public void The_readers_move_stands_in_place_of_the_status_which_it_tells_on_hover(string code, string move, string status)
    {
        UseLanguage(code);

        IRenderedComponent<TaskCard> card = Show(TASK with { IsYourMove = true });

        Assert.Equal((move, status), (card.Find(".card-facts > .card-move").TextContent, card.Find(".card-move").GetAttribute("title")));
        Assert.Empty(card.FindAll(".status-badge"));
        Assert.Equal(status, Show(TASK).Find(".status-badge").TextContent.Trim());
        Assert.Empty(Show(TASK).FindAll(".card-move"));
    }

    [Fact]
    public void A_task_in_an_Intake_with_nothing_else_to_say_shows_the_readers_move() =>
        Assert.Single(Show(new TaskRow(22, "Light the set", WorkStatus.ToDo, 0, IsInIntake: true) { IsYourMove = true }).FindAll(".card-facts > .card-move"));

    [Fact]
    public void What_is_owed_in_My_Tasks_is_not_said_twice()
    {
        IRenderedComponent<TaskCard> card = Render<TaskCard>(parameters => parameters.Add(shown => shown.Task, TASK with { IsYourMove = true }).Add(shown => shown.Cue, "<b>Review due</b>"));

        Assert.Single(card.FindAll(".card-facts > b"));
        Assert.Empty(card.FindAll(".card-move"));
        Assert.Single(card.FindAll(".card-review"));
    }

    [Fact]
    public void The_subtask_count_is_among_what_gives_way_on_a_full_line()
    {
        Assert.Single(Show(TASK with { SubtaskCount = 3 }).FindAll(".card-facts > .card-extras > .subtask-count"));
        Assert.Empty(Show(TASK).FindAll(".card-extras"));
    }

    [Fact]
    public void A_card_follows_a_verdict_given_in_the_pane_beside_it()
    {
        DeliverableView code = Pending(1) with { CanAnswer = true };
        TaskDetail before = DefaultServerAnswers.BARE_TASK_DETAIL with { Status = WorkStatus.InReview, Review = WorkReviewView.Empty.With([code, Pending(2)]) };
        TaskDetail after = before with { Review = WorkReviewView.Empty.With([code with { CanAnswer = false, Outcome = ReviewOutcome.Approved }, Pending(2)]) };
        TaskRow row = TASK with { ReviewProgress = before.ReviewProgress, IsYourMove = true };

        TaskRow followed = row.Following(before, after);

        Assert.Equal((new ReviewProgress(0, 2), new ReviewProgress(1, 2), false), (row.ReviewProgress, followed.ReviewProgress, followed.IsYourMove));
        Assert.Equal((new ReviewProgress(0, 2), true), (followed.Following(after, before).ReviewProgress, followed.Following(after, before).IsYourMove));
    }

    [Fact]
    public void A_task_closed_by_hand_is_nobodys_move_and_has_no_progress()
    {
        TaskRow closed = (TASK with { IsYourMove = true }).MovedTo(WorkStatus.Done);

        Assert.Equal((default(ReviewProgress), false), (closed.ReviewProgress, closed.IsYourMove));
    }

    private static DeliverableView Pending(long id) => new(id, $"Part {id}", false, ApprovalRule.All, ReviewOutcome.Pending, false, 0, 1, [], [], [], IsPending: true);

    private IRenderedComponent<TaskCard> Show(TaskRow task) => Render<TaskCard>(parameters => parameters.Add(card => card.Task, task));
}
