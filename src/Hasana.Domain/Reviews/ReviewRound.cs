using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Attachments;
using Hasana.Domain.Calendar;
using Hasana.Domain.GitHub;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>One submission of a deliverable for review, with the verdicts given on it.</summary>
[Index(nameof(DeliverableId), nameof(Number), IsUnique = true)]
public sealed class ReviewRound : IWorkRecord, IReminded, IAuthorReminded, IAskedRound
{
    public const int MAX_NOTE_LENGTH = 2_000;

    public long Id { get; set; }

    public long DeliverableId { get; set; }

    /// <summary>The place of the round among its deliverable's, counting from 1.</summary>
    public int Number { get; set; }

    /// <summary>The id of the person who asked for the round.</summary>
    public long AuthorId { get; set; }

    /// <summary>Whether the Author's agent asked for them.</summary>
    public bool IsByAgent { get; set; }

    public DateTimeOffset SubmittedAt { get; set; }

    /// <summary>The Author's words to the reviewers, such as what to look at or what changed since the round before; empty for none.</summary>
    [StringLength(MAX_NOTE_LENGTH)]
    public string Note { get; set; } = string.Empty;

    /// <summary>When a cancelled request or a status set by hand ended the round; null while it takes verdicts.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>Whether it was a status set by a Rule that ended the round, which a changed verdict opens again.</summary>
    public bool IsEndedByRule { get; set; }

    /// <summary>Whether an Approve given on an earlier round still counts on this one.</summary>
    public bool ShouldKeepApprovals { get; set; }

    /// <summary>How many times the work it asks about changed: its attachments, or the name or link of its deliverable; an Approve of an earlier revision is stale.</summary>
    public int Revision { get; set; }

    /// <summary>The date a reviewer should give a verdict by.</summary>
    public DateOnly DueDate { get; set; }

    /// <summary>How many working days <see cref="DueDate" /> allows, which a later round gets again.</summary>
    public int DueWorkingDays { get; set; }

    /// <summary>When <see cref="DueDate" /> last started: on submission, or when it was started over.</summary>
    public DateTimeOffset DueStartedAt { get; set; }

    /// <summary>The date the unrouted team was last reminded is near; null until it is.</summary>
    public DateOnly? TeamDueSoonRemindedFor { get; set; }

    /// <summary>The date the unrouted team was last told has passed; null until it is.</summary>
    public DateOnly? TeamLateRemindedFor { get; set; }

    /// <summary>The date the Author was last told has passed; null until they are.</summary>
    public DateOnly? AuthorLateRemindedFor { get; set; }

    /// <summary>Whether GitHub decides the round.</summary>
    public bool IsMirrored { get; set; }

    /// <summary>What GitHub's state of the pull request comes to on a mirrored round.</summary>
    public ReviewOutcome MirroredOutcome { get; set; }

    /// <summary>When the review, merge or close that brought a mirrored round to its outcome was made on GitHub; null while it waits.</summary>
    public DateTimeOffset? MirroredAt { get; set; }

    /// <summary>Whether the merge of its pull request approved a mirrored round.</summary>
    public bool IsApprovedByMerge { get; set; }

    /// <summary>Whether the round is approved only once its pull request is merged.</summary>
    public bool ShouldRequireMerge { get; set; }

    /// <summary>Whether GitHub started the round, not a person.</summary>
    public bool IsStartedByGitHub { get; set; }

    public List<ReviewVerdict> Verdicts { get; set; } = new();

    /// <summary>The approvals and change requests first seen on GitHub during the round.</summary>
    public List<GitHubReview> GitHubReviews { get; set; } = new();

    public List<Attachment> Attachments { get; set; } = new();

    /// <summary>Every ask of a reviewer, an unrouted team or GitHub during the round.</summary>
    public List<RoundAsk> Asks { get; set; } = new();

    public Deliverable Deliverable { get; set; } = null!;

    public Person Author { get; set; } = null!;

    DateOnly IAskedRound.AnswerDate => DueDate;

    DateOnly? IReminded.DueSoonRemindedFor
    {
        get => TeamDueSoonRemindedFor;
        set => TeamDueSoonRemindedFor = value;
    }

    DateOnly? IReminded.LateRemindedFor
    {
        get => TeamLateRemindedFor;
        set => TeamLateRemindedFor = value;
    }

    /// <summary>Takes what <paramref name="decision" /> brings a mirrored round to, keeping what decided one that already had its outcome.</summary>
    public void Mirror(MirroredDecision decision)
    {
        if (decision.Outcome == MirroredOutcome)
            return;

        MirroredOutcome = decision.Outcome;
        MirroredAt = decision.At;
        IsApprovedByMerge = decision.IsByMerge;
    }

    /// <summary>Takes the date verdicts are wanted by.</summary>
    public void SetDue(ReviewDue due)
    {
        DueDate = due.Date;
        DueWorkingDays = due.WorkingDays;
    }

    /// <summary>Gives whoever is asked now the same working days again, from today.</summary>
    public void StartDueOver(WorkingCalendar calendar)
    {
        SetDue(ReviewDue.Again(calendar, DueWorkingDays));
        DueStartedAt = calendar.Now;
        ForgetTeamReminders();
    }

    /// <summary>The verdicts the person gave on the round and then others in place of.</summary>
    public IReadOnlyList<ReviewVerdict> ReplacedOf(long personId) => Verdicts.Where(verdict => verdict.IsReplaced && verdict.ReviewerId == personId).ToList();

    /// <summary>Counts a change of the work that leaves the Approves given on it standing.</summary>
    public void Revise()
    {
        foreach (ReviewVerdict verdict in Verdicts.Where(verdict => verdict.Revision == Revision))
            verdict.Revision++;

        Revision++;
    }

    /// <summary>Forgets that a team was reminded of the date, for a team newly asked.</summary>
    public void ForgetTeamReminders()
    {
        TeamDueSoonRemindedFor = null;
        TeamLateRemindedFor = null;
    }
}
