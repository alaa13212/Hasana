using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>What Inbox items say beside their sentence: the start of what was written, and the dates a Due date moved between.</summary>
public sealed class InboxItemNoteTests(PostgresContainer postgres) : InboxNewsTestsBase(postgres)
{
    [Fact]
    public async Task A_comment_and_a_verdict_show_the_start_of_what_was_written_in_plain_words()
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);
        await CommentAsync(Cast.Sara, "The **cape** looks heavy");
        await CommentAsync(Cast.Sara, $"[@x](hasana:person/{Cast.Mona.Id}) {new string('b', 400)}");
        await Cast.Mona.RequestApprovalAsync(Asked, Cast.Sara);
        await VerdictAsync(Cast.Sara, (Verdict.RequestChanges, "Make the sky darker"));

        Assert.Equal("The cape looks heavy", await NoteAsync(Cast.Mona, NoticeKind.TaskCommented));
        string mentioned = (await NoteAsync(Cast.Mona, NoticeKind.MentionedYou))!;
        Assert.StartsWith("@Mona Al-Saud bbb", mentioned.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.InRange(mentioned.Length, 140, 150);
        Assert.Equal("Make the sky darker", await NoteAsync(Cast.Mona, NoticeKind.ReviewChangesRequested));
    }

    [Fact]
    public async Task A_verdict_without_a_comment_shows_none()
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);
        await Cast.Mona.RequestApprovalAsync(Asked, Cast.Sara, Cast.Lina);

        await VerdictAsync(Cast.Sara, (Verdict.Approve, string.Empty));

        Assert.Null(await NoteAsync(Cast.Mona, NoticeKind.ReviewApproved));
    }

    [Theory]
    [InlineData(DecisionOutcome.OptionPicked, "It prints better", NoticeKind.DecisionMade, "\u2068Painted\u2069: It prints better")]
    [InlineData(DecisionOutcome.OptionPicked, "", NoticeKind.DecisionMade, "Painted")]
    [InlineData(DecisionOutcome.Answered, "Do **both**", NoticeKind.DecisionMade, "Do both")]
    [InlineData(DecisionOutcome.RevisionAsked, "Add the costs", NoticeKind.DecisionRevisionAsked, "Add the costs")]
    public async Task An_answered_decision_shows_the_option_picked_and_the_start_of_the_answer(DecisionOutcome outcome, string answer, NoticeKind kind, string note)
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);
        await Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = Asked, Question = "Flat or painted?", DeciderId = Cast.Sara.Id, Options = [new DecisionOptionForm { Name = "Flat" }, new DecisionOptionForm { Name = "Painted" }] }, Ct);
        DecisionRequestView request = Assert.Single((await Cast.Sara.Tasks.GetTaskAsync(Asked, Ct)).DecisionRequests!);

        long? picked = outcome == DecisionOutcome.OptionPicked ? request.Rounds[0].Options.Single(option => option.Name == "Painted").Id : null;
        await Cast.Sara.DecisionRequests.DecideAsync(new DecideForm { TaskId = Asked, DecisionRequestId = request.Id, Version = request.Version, Outcome = outcome, OptionId = picked, Answer = answer }, Ct);

        InboxItemView told = Assert.Single(await ItemsAsync(Cast.Mona), item => item.Kind == kind);
        Assert.Equal(("Flat or painted?", note), (told.Asked, told.Note));
    }

    [Fact]
    public async Task A_declined_request_and_a_declined_review_show_the_reason()
    {
        await Cast.Workspace.Server.Api<IIntakeService>(Cast.Lina.Browser).DeclineAsync(new DeclineForm { TaskId = Asked, Reason = "Not this quarter" }, Ct);
        Assert.Equal("Not this quarter", await NoteAsync(Cast.Huda, NoticeKind.Declined));

        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Ink the hero");
        await Cast.Mona.RequestApprovalAsync(task, Cast.Sara);
        await Cast.Sara.Reviews.DeclineAsync(new DeclineReviewForm { TaskId = task, DeliverableId = await Cast.Sara.FirstDeliverableIdAsync(task), Comment = "Out of office" }, Ct);

        Assert.Equal("Out of office", Assert.Single(await ItemsAsync(Cast.Mona, task), item => item.Kind == NoticeKind.ReviewDeclined).Note);
    }

    [Fact]
    public async Task A_moved_Due_date_shows_where_it_was_and_is_and_its_undoing_the_way_back()
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);
        await Cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(Asked, null), Ct);
        await Cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(Asked, Day(16)), Ct);
        Assert.Equal(new DateMove(null, Day(16)), await MoveAsync(NoticeKind.DueDateChanged));

        DateChangeResult moved = await Cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(Asked, Day(20)), Ct);
        Assert.Equal(new DateMove(Day(16), Day(20)), await MoveAsync(NoticeKind.DueDateChanged));

        await Cast.Mona.Undo.UndoAsync(moved.UndoToken!.Value, Ct);
        Assert.Equal(new DateMove(Day(20), Day(16)), await MoveAsync(NoticeKind.DueDateChangeUndone));

        async Task<DateMove?> MoveAsync(NoticeKind kind) => (await ItemsAsync(Cast.Huda)).Where(item => item.Kind == kind).MaxBy(item => item.Id)!.DueDateMove;
    }

    private async Task<string?> NoteAsync(TestWorkspace.Member member, NoticeKind kind) => Assert.Single(await ItemsAsync(member), item => item.Kind == kind).Note;
}
