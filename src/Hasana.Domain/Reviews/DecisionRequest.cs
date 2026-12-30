using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>A review asking which way to go on a task, answered in numbered rounds; a task may have several.</summary>
[Index(nameof(TaskId))]
public sealed class DecisionRequest : ITaskScoped, ISupersedable
{
    public long Id { get; set; }

    public long TaskId { get; set; }

    /// <summary>Whether the task cannot be completed while the request is open.</summary>
    public bool IsRequired { get; set; }

    /// <summary>Who was told that it is stalled, as <see cref="TakeStall" /> last noted.</summary>
    public StallAudience StallToldTo { get; set; }

    /// <summary>Counts the changes to the request; of two made at once, one is refused.</summary>
    [ConcurrencyCheck]
    public int Version { get; set; }

    /// <summary>The id of the Review type it was asked with, which may since be removed; null for none.</summary>
    public long? TypeId { get; set; }

    /// <summary>The name of that Review type when it was asked; empty for none.</summary>
    [StringLength(ReviewType.MAX_NAME_LENGTH)] public string TypeName { get; set; } = string.Empty;

    /// <summary>The words for sending it back and declining it.</summary>
    public DecisionNames Outcomes { get; set; } = DecisionNames.Standard;

    /// <summary>The rounds, the first one first.</summary>
    public List<DecisionRound> Rounds { get; set; } = new();

    public TaskItem Task { get; set; } = null!;

    /// <summary>The Recorded decisions that supersede its Decision; it is superseded while one of them is not withdrawn.</summary>
    public List<SupersededDecision> SupersededBy { get; set; } = new();

    public DecisionRound CurrentRound => Rounds.MaxBy(round => round.Number) ?? throw new InvalidOperationException("A Decision request has a round once asked.");

    /// <summary>Whether the decider's answer is waited for.</summary>
    public bool IsWaiting => CurrentRound is { EndedAt: null, Outcome: null };

    /// <summary>Whether it waits for a decider who is deactivated, until somebody else is asked; its decider needs to be loaded.</summary>
    public bool IsStalled => IsWaiting && CurrentRound.Decider is { IsDeactivated: true };

    /// <summary>Whether the request is neither decided nor withdrawn: it waits for its decider, or for its Author to ask again.</summary>
    public bool IsOpen => CurrentRound is { EndedAt: null, Outcome: null or DecisionOutcome.RevisionAsked };

    /// <summary>Whether the current round was sent back for the Author to revise.</summary>
    public bool IsSentBack => CurrentRound is { EndedAt: null, Outcome: DecisionOutcome.RevisionAsked };

    /// <summary>Whether a decision is recorded.</summary>
    public bool IsDecided => CurrentRound.Outcome is { } outcome && DecisionRound.DECIDING_OUTCOMES.Contains(outcome);

    /// <summary>Starts the next round, asking <paramref name="terms" />.</summary>
    public void Ask(DecisionTerms terms, DecisionStart start)
    {
        DecisionRound round = new() { Number = Rounds.Count + 1, AuthorId = start.AuthorId, AskedAt = start.At, AnswerStartedAt = start.At };
        Rounds.Add(round);
        Change(terms);
    }

    /// <summary>Asks <paramref name="terms" /> in the current round instead, keeping an option whose name and trade-off stay.</summary>
    public void Change(DecisionTerms terms)
    {
        DecisionRound round = CurrentRound;
        if (round.DeciderId != terms.DeciderId || round.TeamId != terms.TeamId)
            round.ForgetReminders();

        if (round.AnswerBy != terms.AnswerDue.Date)
            round.SetAnswerDue(terms.AnswerDue);

        if (round.DeciderId != terms.DeciderId)
            round.Decider = null;

        round.Question = terms.Question;
        round.Context = terms.Context;
        round.DeciderId = terms.DeciderId;
        round.TeamId = terms.TeamId;
        List<DecisionOption> before = round.Options.ToList();
        round.Options.Clear();
        foreach ((int index, DecisionOptionTerms option) in terms.Options.Index())
        {
            DecisionOption kept = before.FirstOrDefault(item => item.Name == option.Name && item.TradeOff == option.TradeOff)
                                  ?? new DecisionOption { Name = option.Name, TradeOff = option.TradeOff };
            kept.Position = index + 1;
            round.Options.Add(kept);
        }

        Version++;
    }

    /// <summary>Notes that the attachments of the current round changed, which moves the request to a new version.</summary>
    public void ChangeAttachments() => Version++;

    /// <summary>Takes whether the request holds the task's completion.</summary>
    public void SetRequired(bool isRequired)
    {
        if (IsRequired == isRequired)
            return;

        IsRequired = isRequired;
        Version++;
    }

    /// <summary>Gives whoever is asked now the same working days again, from today.</summary>
    public void StartAnswerByOver(WorkingCalendar calendar)
    {
        CurrentRound.SetAnswerDue(ReviewDue.Again(calendar, CurrentRound.AnswerWorkingDays));
        CurrentRound.AnswerStartedAt = calendar.Now;
        Version++;
    }

    /// <summary>Keeps the record of who was asked in the current round as the request stands.</summary>
    public void NoteAsks(AskMoment moment)
    {
        DecisionRound round = CurrentRound;
        AskEnd end = round.DecidedAt is { } decidedAt ? new AskEnd(AskEnding.Answered, decidedAt)
            : round.EndedAt is { } withdrawnAt ? new AskEnd(AskEnding.Cancelled, withdrawnAt)
            : new AskEnd(moment.Task.IsClosed || IsStalled ? AskEnding.Settled : AskEnding.TakenBack, moment.At);
        round.FollowAsks(new AskStanding(IsWaiting && !IsStalled && !moment.Task.IsClosed ? [new Askee(round.DeciderId, round.TeamId)] : [], moment, _ => end));
    }

    /// <summary>Who stalls the request and whom to tell, each once for as long as it is stalled and only while its task is not closed; null otherwise.</summary>
    public Stall? TakeStall(bool isTaskClosed)
    {
        StallAudience before = StallToldTo;
        StallToldTo = IsStalled && !isTaskClosed ? Stall.AudienceAfter(before, CurrentRound.Author) : StallAudience.Nobody;
        return StallToldTo > before ? new Stall(CurrentRound.DeciderId!.Value, StallToldTo == StallAudience.Author ? CurrentRound.AuthorId : null) : null;
    }

    /// <summary>Whether the date the answer is wanted by passed while the decider is waited on.</summary>
    public bool IsAnswerLate(DateOnly today) => IsWaiting && today > CurrentRound.AnswerBy;

    /// <summary>The reminders of the answer-by date not yet sent, which it notes as sent.</summary>
    public IReadOnlyList<Reminder> TakeReminders(WorkingCalendar calendar)
    {
        DecisionRound round = CurrentRound;
        if (!IsWaiting || IsStalled || ReminderWindow.Of(round.AnswerBy, calendar) is not { } window)
            return [];

        List<Reminder> reminders = new();
        if (window.Take(round))
        {
            reminders.Add(round.TeamId is { } teamId
                ? new Reminder(window.IsLate ? NoticeKind.TeamDecisionLate : NoticeKind.TeamDecisionDueSoon, TeamId: teamId, DecisionRound: round)
                : new Reminder(window.IsLate ? NoticeKind.DecisionLate : NoticeKind.DecisionDueSoon, round.DeciderId, DecisionRound: round));
        }

        if (window.TakeForAuthor(round))
            reminders.Add(new Reminder(NoticeKind.DecisionLateForAuthor, round.AuthorId, DecisionRound: round));

        return reminders;
    }

    /// <summary>Why the decision is not taken, or null when it is.</summary>
    public DecisionDenial? Check(DecisionAttempt attempt)
    {
        if (CurrentRound.DeciderId != attempt.DeciderId)
            return DecisionDenial.NotTheDecider;

        if (!IsWaiting)
            return DecisionDenial.NotWaiting;

        if (attempt.Version != Version)
            return DecisionDenial.Changed;

        if (attempt.Outcome == DecisionOutcome.Declined && Outcomes.IsDeclineHidden)
            return DecisionDenial.DeclineNotOffered;

        return attempt.Outcome == DecisionOutcome.OptionPicked && CurrentRound.Options.All(option => option.Id != attempt.OptionId)
            ? DecisionDenial.UnknownOption
            : null;
    }

    /// <summary>Records at <paramref name="now" /> a decision <see cref="Check" /> allows.</summary>
    public void Decide(DecisionAttempt attempt, DateTimeOffset now)
    {
        DecisionRound round = CurrentRound;
        round.Outcome = attempt.Outcome;
        round.Answer = attempt.Answer;
        round.DecidedAt = now;
        round.IsAnsweredByAgent = attempt.IsByAgent;
        foreach (DecisionOption option in round.Options)
            option.IsChosen = attempt.Outcome == DecisionOutcome.OptionPicked && option.Id == attempt.OptionId;

        Version++;
    }

    /// <summary>Withdraws the open request at <paramref name="now" />.</summary>
    public void Withdraw(DateTimeOffset now)
    {
        CurrentRound.EndedAt = now;
        Version++;
    }

    /// <summary>Opens the withdrawn request again as it stood.</summary>
    public void UndoWithdraw()
    {
        CurrentRound.EndedAt = null;
        Version++;
    }

    /// <summary>What <paramref name="viewer" /> may do on this Decision request.</summary>
    public DecisionRights RightsFor(ReviewViewer viewer)
    {
        bool isDecider = CurrentRound.DeciderId == viewer.PersonId;
        return new DecisionRights(
            isDecider && !viewer.IsBarredFromReview && !viewer.IsTaskClosed && IsWaiting,
            CheckChange(viewer) is null,
            CheckAskAgain(viewer) is null,
            CheckWithdraw(viewer) is null,
            CheckAttach(viewer, CurrentRound.Number) is null,
            CurrentRound.TeamId is not null && !viewer.IsTaskClosed && IsWaiting && viewer.CanRoute);
    }

    /// <summary>Why <paramref name="viewer" /> may not route this team Decision request to <paramref name="targetId" />, or null when they may.</summary>
    public ReviewActionDenial? CheckRoute(ReviewViewer viewer, long targetId) =>
        CurrentRound.TeamId is null ? ReviewActionDenial.NotTeamRouted :
        viewer.IsTaskClosed ? ReviewActionDenial.ClosedTaskNotReviewed :
        !IsWaiting ? ReviewActionDenial.DecisionNotWaiting :
        !viewer.CanRoute ? ReviewActionDenial.RouteNotAllowed :
        targetId == CurrentRound.AuthorId ? ReviewActionDenial.AuthorCannotDecide :
        null;

    /// <summary>Routes the unrouted team Decision request to <paramref name="targetId" /> and returns the team id.</summary>
    public long Route(long targetId)
    {
        long teamId = CurrentRound.TeamId!.Value;
        CurrentRound.TeamId = null;
        CurrentRound.DeciderId = targetId;
        CurrentRound.ForgetReminders();
        Version++;
        return teamId;
    }

    /// <summary>Why <paramref name="viewer" /> may not ask this Decision request again, or null when they may.</summary>
    public ReviewActionDenial? CheckAskAgain(ReviewViewer viewer) =>
        !viewer.CanChange ? ReviewActionDenial.ProjectChangeNotAllowed :
        viewer.IsTaskClosed ? ReviewActionDenial.ClosedTaskNotReviewed :
        !IsSentBack ? ReviewActionDenial.DecisionNotSentBack :
        null;

    /// <summary>Why <paramref name="viewer" /> may not change this Decision request, or null when they may.</summary>
    public ReviewActionDenial? CheckChange(ReviewViewer viewer) =>
        !viewer.CanChange ? ReviewActionDenial.ProjectChangeNotAllowed :
        viewer.IsTaskClosed ? ReviewActionDenial.ClosedTaskNotReviewed :
        !IsWaiting ? ReviewActionDenial.DecisionNotWaiting :
        CurrentRound.DeciderId == viewer.PersonId ? ReviewActionDenial.AuthorCannotDecide :
        null;

    /// <summary>Why <paramref name="viewer" /> may not withdraw this Decision request, or null when they may.</summary>
    public ReviewActionDenial? CheckWithdraw(ReviewViewer viewer) =>
        !viewer.CanChange ? ReviewActionDenial.ProjectChangeNotAllowed :
        viewer.IsTaskClosed ? ReviewActionDenial.ClosedTaskNotReviewed :
        !IsOpen ? ReviewActionDenial.DecisionNotOpen :
        null;

    /// <summary>Why <paramref name="viewer" /> may not change attachments on round <paramref name="round" />, or null when they may.</summary>
    public ReviewActionDenial? CheckAttach(ReviewViewer viewer, int? round) =>
        !viewer.CanChange ? ReviewActionDenial.ProjectChangeNotAllowed :
        viewer.IsTaskClosed ? ReviewActionDenial.ClosedTaskNotReviewed :
        !IsWaiting || round != CurrentRound.Number ? ReviewActionDenial.DecisionNotWaiting :
        CurrentRound.DeciderId == viewer.PersonId ? ReviewActionDenial.AuthorCannotDecide :
        null;
}
