using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Attachments;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>One thing the asking side of a task wants handed over at the least.</summary>
[Index(nameof(TaskId))]
public sealed class ExpectedDeliverable : ITaskScoped
{
    public const int MAX_NAME_LENGTH = Deliverable.MAX_NAME_LENGTH;

    public const int MAX_NOTE_LENGTH = 500;

    public const int MAX_REASON_LENGTH = 500;

    /// <summary>The most one task lists.</summary>
    public const int MAX_PER_TASK = 20;

    /// <summary>How the malware scanner may stand to a file that is handed over.</summary>
    public static readonly ScanState[] TAKEN_SCANS = [ScanState.Ready, ScanState.Scanning];

    public long Id { get; set; }

    public long TaskId { get; set; }

    /// <summary>The id of the kind of deliverable expected; null for none.</summary>
    public long? KindId { get; set; }

    /// <summary>Empty when it goes by the name of its kind.</summary>
    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    [StringLength(MAX_NOTE_LENGTH)] public string Note { get; set; } = string.Empty;

    /// <summary>The id of the person who is to approve it; null for nobody or a team.</summary>
    public long? ApproverId { get; private set; }

    /// <summary>The id of the team that is to approve it; null for nobody or a person.</summary>
    public long? ApproverTeamId { get; private set; }

    /// <summary>Who is to approve it; null for nobody.</summary>
    [NotMapped]
    public ExpectedApprover? NamedApprover
    {
        get => ApproverId is { } personId ? ExpectedApprover.Person(personId) : ApproverTeamId is { } teamId ? ExpectedApprover.Team(teamId) : null;
        set => (ApproverId, ApproverTeamId) = (value is { IsTeam: false } person ? person.Id : null, value is { IsTeam: true } team ? team.Id : null);
    }

    public ExpectedState State { get; private set; }

    /// <summary>The id of the attachment of the task it was handed over as; null for none.</summary>
    public long? AttachmentId { get; private set; }

    /// <summary>The id of the Deliverable whose review says where it stands; null for none.</summary>
    public long? DeliverableId { get; private set; }

    /// <summary>Why it is Not needed; null while it is needed.</summary>
    [StringLength(MAX_REASON_LENGTH)] public string? NotNeededReason { get; private set; }

    /// <summary>The id of the person who marked it Not needed; null while it is needed.</summary>
    public long? NotNeededById { get; private set; }

    /// <summary>Whether it takes a review to hand it over: somebody is to approve it, or it is a Pull request. Needs its kind loaded.</summary>
    [NotMapped]
    public bool IsReviewed => NamedApprover is not null || Kind is { IsMirrored: true };

    /// <summary>Whether a review says where it stands; its Deliverable may be gone.</summary>
    [NotMapped]
    public bool IsFollowing => State != ExpectedState.NotNeeded && (Deliverable is not null || DeliverableId is not null || State is ExpectedState.InReview or ExpectedState.SentBack);

    /// <summary>Whether it is left with the assignee now, by the review of its Deliverable where that is loaded: needed, and missing or sent back.</summary>
    [NotMapped]
    public bool IsLeftToDeliver => State != ExpectedState.NotNeeded && (Deliverable is { } deliverable ? StateBy(deliverable) : State) is ExpectedState.Missing or ExpectedState.SentBack;

    /// <summary>What it goes by; needs its kind loaded.</summary>
    [NotMapped]
    public ExpectedDeliverableName GoesBy => ExpectedDeliverableName.Of(Name, Kind is null ? null : (Kind.Name, Kind.Carries));

    /// <summary>What the asking side set on it.</summary>
    [NotMapped]
    public ExpectedDeliverableValues Values => new(KindId, Name, Note, NamedApprover);

    public TaskItem Task { get; set; } = null!;

    public DeliverableKind? Kind { get; set; }

    public Person? Approver { get; set; }

    public Team? ApproverTeam { get; set; }

    public Attachment? Attachment { get; private set; }

    public Deliverable? Deliverable { get; private set; }

    public Person? NotNeededBy { get; private set; }

    /// <summary>Whether whoever is to approve it, if anybody, was asked to on the current round of <paramref name="deliverable" />, which they may have passed on since; also when GitHub decides that round.</summary>
    public bool IsApproverAsked(Deliverable deliverable)
    {
        if (NamedApprover is not { } approver || deliverable.IsMirrored)
            return true;

        bool isSeated = approver.IsTeam
            ? deliverable.TeamId == approver.Id || deliverable.Reviewers.Any(reviewer => reviewer.TeamId == approver.Id)
            : deliverable.IsReviewer(approver.Id);
        return isSeated || deliverable.CurrentRound.Asks.Any(ask => (approver.IsTeam ? ask.TeamId : ask.PersonId) == approver.Id);
    }

    /// <summary>What <paramref name="viewer" /> may do with it now; needs its kind loaded, and its Deliverable with the reviewers, rounds and asks of that.</summary>
    public ExpectedRights RightsFor(ExpectedViewer viewer) => new(
        CheckChange(viewer) is null,
        CheckHandOver(viewer) is null,
        State == ExpectedState.Delivered && CheckTakeBack(viewer) is null,
        CheckMarkNotNeeded(viewer) is null,
        State == ExpectedState.NotNeeded && CheckPutBack(viewer) is null)
    {
        CanAsk = (State == ExpectedState.SentBack ? IsAskedAnewBy(viewer) : IsReviewed) && CheckAsk(viewer) is null,
    };

    /// <summary>Why <paramref name="viewer" /> may not change or remove it; null when they may.</summary>
    public ExpectedDenial? CheckChange(ExpectedViewer viewer) => viewer.CheckAdd() ?? State switch
    {
        ExpectedState.Missing or ExpectedState.NotNeeded or ExpectedState.SentBack => null,
        ExpectedState.Delivered => ExpectedDenial.HandedOver,
        ExpectedState.InReview => ExpectedDenial.InReview,
        _ => throw new InvalidOperationException($"No rule says whether an Expected deliverable that is {State} may be changed."),
    };

    /// <summary>Why <paramref name="viewer" /> may not hand it over without a review; null when they may. Needs its kind loaded.</summary>
    public ExpectedDenial? CheckHandOver(ExpectedViewer viewer) => CheckFill(viewer) ?? (IsReviewed ? ExpectedDenial.NeedsReview : null);

    /// <summary>Why <paramref name="viewer" /> may not hand it over as a Deliverable of its task, whatever its review; null when they may.</summary>
    public ExpectedDenial? CheckFill(ExpectedViewer viewer) => viewer.CheckDeliver() ?? CheckLeftToDeliver();

    /// <summary>Why <paramref name="viewer" /> may not take it back; null when they may.</summary>
    public ExpectedDenial? CheckTakeBack(ExpectedViewer viewer) => viewer.CheckDeliver();

    /// <summary>Why nobody may take off <paramref name="task" /> what one of its Expected deliverables was handed over as; null when that may be.</summary>
    public static ExpectedDenial? CheckLoseWork(TaskItem task) => task.IsClosed ? ExpectedDenial.TaskClosed : null;

    /// <summary>Why <paramref name="viewer" /> may not mark it Not needed; null when they may.</summary>
    public ExpectedDenial? CheckMarkNotNeeded(ExpectedViewer viewer) => viewer.CheckDeliver() ?? CheckLeftToDeliver();

    /// <summary>Why <paramref name="viewer" /> may not ask for its review; null when they may.</summary>
    public ExpectedDenial? CheckAsk(ExpectedViewer viewer) => viewer.CheckAsk() ?? CheckLeftToDeliver();

    /// <summary>Why <paramref name="viewer" /> may not put it back among what is needed; null when they may.</summary>
    public ExpectedDenial? CheckPutBack(ExpectedViewer viewer) =>
        viewer.CanWrite || (viewer.PersonId is { } personId && personId == NotNeededById) ? viewer.CheckOpen() : ExpectedDenial.PutBackNotAllowed;

    /// <summary>Hands it over with nothing to show for it.</summary>
    public void HandOver()
    {
        State = ExpectedState.Delivered;
        (DeliverableId, Deliverable) = (null, null);
    }

    /// <summary>Hands it over as <paramref name="attachment" />.</summary>
    public void HandOver(Attachment attachment)
    {
        HandOver();
        Attachment = attachment;
    }

    /// <summary>Hands it over as <paramref name="deliverable" />, whose review says where it stands from now on. Needs what <see cref="Follow" /> needs.</summary>
    public void HandOver(Deliverable deliverable)
    {
        (AttachmentId, Attachment) = (null, null);
        Deliverable = deliverable;
        Follow();
    }

    /// <summary>Stands in review as <paramref name="deliverable" />, whose round was just asked for.</summary>
    public void Ask(Deliverable deliverable) => (Deliverable, State) = (deliverable, ExpectedState.InReview);

    /// <summary>
    ///     Stands as the review of its Deliverable, whose reviewers and rounds with their verdicts and attachments are loaded, says, and missing without one or when the
    ///     Deliverable is not what it expects any more. Needs its kind loaded.
    /// </summary>
    public void Follow()
    {
        State = Deliverable is { } deliverable ? StateBy(deliverable) : ExpectedState.Missing;
        (NotNeededReason, NotNeededById, NotNeededBy) = (null, null, null);
    }

    /// <summary>Stands as its Deliverable no longer when that is not what it expects any more, and is missing then unless it is Not needed. Needs what <see cref="Follow" /> needs.</summary>
    public void LeaveUnsuited()
    {
        if (Deliverable is not { } deliverable || IsSuitedBy(deliverable))
            return;

        (DeliverableId, Deliverable) = (null, null);
        if (State != ExpectedState.NotNeeded)
            State = ExpectedState.Missing;
    }

    /// <summary>Marks it Not needed for <paramref name="reason" />, as the person with <paramref name="personId" />.</summary>
    public void MarkNotNeeded(string reason, long personId) => (State, NotNeededReason, NotNeededById) = (ExpectedState.NotNeeded, reason, personId);

    /// <summary>Makes it missing again, with nothing handed over and no reason not to need it.</summary>
    public void Miss()
    {
        State = ExpectedState.Missing;
        (AttachmentId, Attachment, DeliverableId, Deliverable) = (null, null, null, null);
        (NotNeededReason, NotNeededById, NotNeededBy) = (null, null, null);
    }

    /// <summary>Why nothing more is to be done to deliver it; null while it is missing or sent back.</summary>
    private ExpectedDenial? CheckLeftToDeliver() => State switch
    {
        ExpectedState.Missing or ExpectedState.SentBack => null,
        ExpectedState.Delivered => ExpectedDenial.HandedOver,
        ExpectedState.NotNeeded => ExpectedDenial.NotNeeded,
        ExpectedState.InReview => ExpectedDenial.InReview,
        _ => throw new InvalidOperationException($"No rule says whether an Expected deliverable that is {State} is left to deliver."),
    };

    /// <summary>Whether <paramref name="viewer" /> asks for its next round with a request that names its reviewers: the last round asked the assignee, or did not ask whoever is to approve it. Never for another of its reviewers.</summary>
    private bool IsAskedAnewBy(ExpectedViewer viewer)
    {
        if (Deliverable is not { } deliverable)
            return false;

        bool isAssigneeAsked = viewer.AssigneeId is { } assigneeId && deliverable.IsReviewer(assigneeId);
        bool isReviewing = viewer.PersonId is { } personId && personId != viewer.AssigneeId && deliverable.IsReviewer(personId);
        return !isReviewing && (isAssigneeAsked || !IsApproverAsked(deliverable));
    }

    /// <summary>Where the review of <paramref name="deliverable" /> has it stand.</summary>
    private ExpectedState StateBy(Deliverable deliverable) => IsSuitedBy(deliverable) ? VerdictRule.ExpectedStateOf(deliverable.Outcome, deliverable.IsOver) : ExpectedState.Missing;

    /// <summary>Whether <paramref name="deliverable" /> was asked as its kind or carries what its kind does.</summary>
    private bool IsSuitedBy(Deliverable deliverable) => Kind is not { } kind || deliverable.KindId == kind.Id || kind.Carried.Takes(OfferedWork.HeldBy(deliverable));
}
