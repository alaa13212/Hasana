using Hasana.Domain.Calendar;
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
    /// <summary>The fewest working days an ask past its date counts as late.</summary>
    public const int LEAST_LATE_DAYS = 1;

    /// <summary>The endings that leave a round waiting on someone else when anyone is waited on.</summary>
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

    /// <summary>When it reached them.</summary>
    public DateTimeOffset AskedAt { get; set; }

    /// <summary>The date their answer was wanted by, as last changed while they were asked.</summary>
    public DateOnly DueDate { get; set; }

    /// <summary>When it ended; null while they are waited on.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>How it ended; null while they are waited on.</summary>
    public AskEnding? Ending { get; set; }

    /// <summary>Whether it ended without an answer and the round went on to wait on others, whose lateness it then is.</summary>
    public bool IsPassedOn { get; set; }

    /// <summary>Whether it arrived pending from Asana and was not asked in Hasana.</summary>
    public bool IsFromImport { get; set; }

    public TaskItem Task { get; set; } = null!;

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

    /// <summary>Ends the ask as <paramref name="end" /> says.</summary>
    public void End(AskEnd end)
    {
        EndedAt = end.At;
        Ending = end.Ending;
    }

    /// <summary>Waits for an answer by <paramref name="due" />, as if the ask had never ended.</summary>
    public void Await(DateOnly due)
    {
        EndedAt = null;
        Ending = null;
        DueDate = due;
    }

    /// <summary>Notes that the round waits on someone, who then answers for its lateness instead of one who left it unanswered.</summary>
    public void NoteWaitedOn() => IsPassedOn |= Ending is { } ending && LEAVING.Contains(ending);

    /// <summary>Whether an answer was waited for at <paramref name="moment" />.</summary>
    public bool IsWaitingAt(DateTimeOffset moment) => AskedAt <= moment && (EndedAt is null || EndedAt > moment);

    /// <summary>
    ///     The working days past the date when the ask ended, or at <paramref name="moment" /> while it waits: at least
    ///     <see cref="LEAST_LATE_DAYS" /> once the date passed, and 0 in time or when the lateness passed on to others.
    /// </summary>
    public int DaysLateAt(DateTimeOffset moment, WorkingCalendar calendar)
    {
        DateOnly day = calendar.DayOf(IsWaitingAt(moment) ? moment : EndedAt ?? moment);
        return IsPassedOn || day <= DueDate ? 0 : Math.Max(LEAST_LATE_DAYS, calendar.WorkingDaysBetween(DueDate, day));
    }
}
