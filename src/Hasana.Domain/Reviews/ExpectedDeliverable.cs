using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Attachments;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>One thing the asking side of a task wants handed over at the least.</summary>
[Index(nameof(TaskId))]
public sealed class ExpectedDeliverable : ExpectedDeliverableBase, ITaskScoped
{
    public const int MAX_NAME_LENGTH = Deliverable.MAX_NAME_LENGTH;

    public const int MAX_NOTE_LENGTH = 500;

    public const int MAX_REASON_LENGTH = 500;

    /// <summary>The most one task lists.</summary>
    public const int MAX_PER_TASK = 20;

    /// <summary>How the malware scanner may stand to a file that is handed over.</summary>
    public static readonly ScanState[] TAKEN_SCANS = [ScanState.Ready, ScanState.Scanning];

    public long TaskId { get; set; }

    public ExpectedState State { get; private set; }

    /// <summary>The id of the attachment of the task it was handed over as; null for none.</summary>
    public long? AttachmentId { get; private set; }

    /// <summary>The id of the approved Deliverable it was handed over as; null for none.</summary>
    public long? DeliverableId { get; private set; }

    /// <summary>Why it is Not needed; null while it is needed.</summary>
    [StringLength(MAX_REASON_LENGTH)] public string? NotNeededReason { get; private set; }

    /// <summary>The id of the person who marked it Not needed; null while it is needed.</summary>
    public long? NotNeededById { get; private set; }

    /// <summary>Whether only a review hands it over: somebody is to approve it, or it is a Pull request. Needs its kind loaded.</summary>
    [NotMapped]
    public bool IsReviewed => NamedApprover is not null || Kind is { IsMirrored: true };

    public TaskItem Task { get; set; } = null!;

    public Attachment? Attachment { get; private set; }

    public Deliverable? Deliverable { get; private set; }

    public Person? NotNeededBy { get; private set; }

    /// <summary>What <paramref name="viewer" /> may do with it now; needs its kind loaded.</summary>
    public ExpectedRights RightsFor(ExpectedViewer viewer) => new(
        CheckChange(viewer) is null,
        CheckHandOver(viewer) is null,
        State == ExpectedState.Delivered && CheckTakeBack(viewer) is null,
        CheckMarkNotNeeded(viewer) is null,
        State == ExpectedState.NotNeeded && CheckPutBack(viewer) is null);

    /// <summary>Why <paramref name="viewer" /> may not change or remove it; null when they may.</summary>
    public ExpectedDenial? CheckChange(ExpectedViewer viewer) => viewer.CheckAdd() ?? State switch
    {
        ExpectedState.Missing or ExpectedState.NotNeeded => null,
        ExpectedState.Delivered => ExpectedDenial.HandedOver,
        _ => throw new InvalidOperationException($"No rule says whether an Expected deliverable that is {State} may be changed."),
    };

    /// <summary>Why <paramref name="viewer" /> may not hand it over; null when they may. Needs its kind loaded.</summary>
    public ExpectedDenial? CheckHandOver(ExpectedViewer viewer) => CheckMarkNotNeeded(viewer) ?? (IsReviewed ? ExpectedDenial.NeedsReview : null);

    /// <summary>Why <paramref name="viewer" /> may not take it back; null when they may.</summary>
    public ExpectedDenial? CheckTakeBack(ExpectedViewer viewer) => viewer.CheckDeliver();

    /// <summary>Why nobody may take off <paramref name="task" /> what one of its Expected deliverables was handed over as; null when that may be.</summary>
    public static ExpectedDenial? CheckLoseWork(TaskItem task) => task.IsClosed ? ExpectedDenial.TaskClosed : null;

    /// <summary>Why <paramref name="viewer" /> may not mark it Not needed; null when they may.</summary>
    public ExpectedDenial? CheckMarkNotNeeded(ExpectedViewer viewer) => viewer.CheckDeliver() ?? State switch
    {
        ExpectedState.Missing => null,
        ExpectedState.Delivered => ExpectedDenial.HandedOver,
        ExpectedState.NotNeeded => ExpectedDenial.NotNeeded,
        _ => throw new InvalidOperationException($"No rule says whether an Expected deliverable that is {State} may be marked Not needed."),
    };

    /// <summary>Why <paramref name="viewer" /> may not put it back among what is needed; null when they may.</summary>
    public ExpectedDenial? CheckPutBack(ExpectedViewer viewer) =>
        viewer.CanWrite || (viewer.PersonId is { } personId && personId == NotNeededById) ? viewer.CheckOpen() : ExpectedDenial.PutBackNotAllowed;

    /// <summary>Hands it over with nothing to show for it.</summary>
    public void HandOver() => State = ExpectedState.Delivered;

    /// <summary>Hands it over as <paramref name="attachment" />.</summary>
    public void HandOver(Attachment attachment)
    {
        HandOver();
        Attachment = attachment;
    }

    /// <summary>Hands it over as <paramref name="deliverable" />.</summary>
    public void HandOver(Deliverable deliverable)
    {
        HandOver();
        Deliverable = deliverable;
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
}
