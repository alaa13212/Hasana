using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>One asking of a person, an unrouted team or GitHub for a Review round or a round of a Decision request, kept once it ended.</summary>
[Index(nameof(TaskId))]
[Index(nameof(PersonId), nameof(AskedAt))]
public sealed class RoundAsk : ITaskScoped
{
    /// <summary>The endings that leave the lateness to whoever the round waits on next, however much later.</summary>
    private static readonly IReadOnlySet<AskEnding> LEAVING = new HashSet<AskEnding> { AskEnding.HandedOver, AskEnding.Declined, AskEnding.TakenBack };

    public long Id { get; set; }

    public long TaskId { get; set; }

    /// <summary>The id of the Review round asked for; null for a decision or once its deliverable was removed.</summary>
    public long? ReviewRoundId { get; set; }

    /// <summary>The id of the round of a Decision request asked for; null for a review.</summary>
    public long? DecisionRoundId { get; set; }

    /// <summary>The id of the person asked; null for a team or GitHub.</summary>
    public long? PersonId { get; set; }

    /// <summary>The id of the team asked to route it; null for a person or GitHub.</summary>
    public long? TeamId { get; set; }

    /// <summary>The id of the first ask of the review or decision this one was handed over or routed from, however many it passed through; null for a first ask.</summary>
    public long? FirstAskId { get; set; }

    /// <summary>When it reached them.</summary>
    public DateTimeOffset AskedAt { get; set; }

    /// <summary>The date their answer was wanted by, as last changed while they were asked.</summary>
    public DateOnly DueDate { get; set; }

    /// <summary>When the round stopped waiting on them; null while it does.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>When they answered, later than <see cref="EndedAt" /> when the round no longer needed it; null without an answer.</summary>
    public DateTimeOffset? AnsweredAt { get; set; }

    /// <summary>How it ended; null while they are waited on.</summary>
    public AskEnding? Ending { get; set; }

    /// <summary>Whether it ended without an answer and the round went on to wait on others, whose lateness it then is.</summary>
    public bool IsPassedOn { get; set; }

    /// <summary>Whether it arrived pending from Asana and was not asked in Hasana.</summary>
    public bool IsFromImport { get; set; }

    public TaskItem Task { get; set; } = null!;

    public RoundAsk? FirstAsk { get; set; }

    public ReviewRound? ReviewRound { get; set; }

    public DecisionRound? DecisionRound { get; set; }

    public Person? Person { get; set; }

    public Team? Team { get; set; }

    public Askee Askee => new(PersonId, TeamId);

    /// <summary>Asks <paramref name="askee" /> at <paramref name="moment" />.</summary>
    public static RoundAsk Of(Askee askee, AskMoment moment) => new()
    {
        Task = moment.Task,
        TaskId = moment.Task.Id,
        PersonId = askee.PersonId,
        TeamId = askee.TeamId,
        AskedAt = moment.At,
        IsFromImport = moment.IsFromImport,
    };

    /// <summary>The ask of <paramref name="askee" />, whom this one was handed over or routed to at <paramref name="moment" />.</summary>
    public RoundAsk PassTo(Askee askee, AskMoment moment)
    {
        RoundAsk next = Of(askee, moment);
        next.FirstAskId = FirstAskId;
        next.FirstAsk = FirstAskId is null && FirstAsk is null ? this : FirstAsk;
        return next;
    }

    /// <summary>Ends the ask as <paramref name="end" /> says.</summary>
    public void End(AskEnd end)
    {
        EndedAt = end.At;
        Ending = end.Ending;
        AnsweredAt = end.Ending == AskEnding.Answered ? end.At : null;
    }

    /// <summary>Takes the answer given at <paramref name="at" /> to an ask that was settled without it, whose lateness stays as it was.</summary>
    public void AnswerSettled(DateTimeOffset at)
    {
        Ending = AskEnding.Answered;
        AnsweredAt = at;
    }

    /// <summary>Waits for an answer by <paramref name="due" />, as if the ask had never ended.</summary>
    public void Await(DateOnly due)
    {
        EndedAt = null;
        AnsweredAt = null;
        Ending = null;
        DueDate = due;
    }

    /// <summary>Notes that the round waits on someone, who then answers for its lateness instead of one who left it unanswered.</summary>
    public void NoteWaitedOn() => IsPassedOn |= Ending is { } ending && LEAVING.Contains(ending);
}
