using System.Text.Json.Serialization;
using Hasana.Application.Attachments;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>An Expected deliverable as its task or template shows it, with who is to approve it, null for nobody.</summary>
/// <param name="Name">Empty when it goes by the name of its kind.</param>
public sealed record ExpectedDeliverableView(long Id, string Name, string Note, DeliverableKindSummary? Kind, ExpectedApproverView? Approver)
{
    /// <summary>One not added yet, that holds nothing.</summary>
    public static ExpectedDeliverableView NEW { get; } = new(0, string.Empty, string.Empty, null, null);

    public ExpectedState State { get; init; }

    /// <summary>The person or team that would approve it were it handed over now; null for nobody, and when whoever hands it over has to name somebody.</summary>
    public ExpectedApproverView? ApproverNow { get; init; }

    /// <summary>What the reader may do with it now.</summary>
    public ExpectedRights Rights { get; init; }

    /// <summary>What it was handed over as; nothing while it is not, or when it was only marked delivered.</summary>
    public HandedOverView HandedOver { get; init; } = HandedOverView.NOTHING;

    /// <summary>The id of the Deliverable whose review says where it stands; null for none.</summary>
    public long? DeliverableId { get; init; }

    /// <summary>Why it is Not needed; empty while it is needed.</summary>
    public string NotNeededReason { get; init; } = string.Empty;

    /// <summary>Whether something is still to be done to deliver it, before any review waits.</summary>
    [JsonIgnore]
    public bool IsLeftToDeliver => State is ExpectedState.Missing or ExpectedState.SentBack;

    /// <summary>Whether it is needed and not delivered.</summary>
    [JsonIgnore]
    public bool IsMissing => State is not (ExpectedState.Delivered or ExpectedState.NotNeeded);

    /// <summary>Whether the reader may ask for its approval now, naming who approves it.</summary>
    [JsonIgnore]
    public bool IsAskable => Rights.CanAsk;

    /// <summary>What it goes by.</summary>
    public ExpectedDeliverableName GoesBy => ExpectedDeliverableName.Of(Name, Kind is null ? null : (Kind.Name, Kind.Carries));

    /// <summary>What the asking side set on it.</summary>
    public ExpectedDeliverableValues Values => new(Kind?.Id, Name, Note, Approver?.Who);

    /// <summary>The view of what is asked of <paramref name="expected" />, whose kind and approver are loaded.</summary>
    public static ExpectedDeliverableView From(ExpectedDeliverableBase expected) => new(expected.Id, expected.Name, expected.Note,
        expected.Kind is null ? null : DeliverableKindSummary.From(expected.Kind),
        ExpectedApproverView.Of(expected));

    /// <summary>The view of <paramref name="expected" />; its kind, its approver and what it was handed over as are loaded.</summary>
    public static ExpectedDeliverableView From(ExpectedDeliverable expected, ExpectedReadout readout) => From(expected) with
    {
        ApproverNow = readout.ApproverNowOf(expected),
        State = expected.State,
        Rights = expected.RightsFor(readout.Viewer, readout.ApproverNowOf(expected)?.Who),
        HandedOver = HandedOverView.Of(expected),
        DeliverableId = expected.DeliverableId,
        NotNeededReason = expected.NotNeededReason ?? string.Empty,
    };

    /// <summary>The view of an item a Rule adds, <paramref name="named" /> as the kind and approver of <paramref name="values" />.</summary>
    public static ExpectedDeliverableView InRule(ExpectedDeliverableValues values, (DeliverableKindSummary? Kind, ExpectedApproverView? Approver) named) => new(0, values.Name, values.Note, named.Kind, named.Approver);

    /// <summary>Whether <paramref name="attachment" /> of the task may be handed over as it: it is on the task itself, not held back, and what the kind carries.</summary>
    public bool Takes(AttachmentView attachment) =>
        attachment.CommentId is null && ExpectedDeliverable.TAKEN_SCANS.Contains(attachment.Scan) && Kind is not null && Kind.Carried.CheckHandedOver(attachment.Url) is null;

    /// <summary>Whether <paramref name="deliverable" /> of the task may be handed over as it.</summary>
    public bool Takes(DeliverableView deliverable) => deliverable.Offered is { } offered && offered.Fills(Kind?.Carried, Approver is not null);

    /// <summary>The view once it is handed over as <paramref name="handedOver" />, before the server answers.</summary>
    public ExpectedDeliverableView Delivered(HandedOverView handedOver) => this with { State = ExpectedState.Delivered, Rights = default, HandedOver = handedOver };

    /// <summary>The view once the review of the Deliverable with <paramref name="deliverableId" /> is asked for it, before the server answers.</summary>
    public ExpectedDeliverableView Asked(long deliverableId) => Following(ExpectedState.InReview) with { DeliverableId = deliverableId };

    /// <summary>The view once it is handed over as <paramref name="deliverable" />, as whose review it stands, before the server answers.</summary>
    public ExpectedDeliverableView Filled(DeliverableView deliverable) => Following(deliverable.ExpectedState) with { DeliverableId = deliverable.Id, HandedOver = HandedOverView.From(deliverable) };

    /// <summary>The view once the review of its Deliverable has it stand as <paramref name="state" />, before the server answers.</summary>
    public ExpectedDeliverableView Following(ExpectedState state) => State == ExpectedState.NotNeeded ? this : this with { State = state, Rights = default };

    /// <summary>The view once it is marked Not needed for <paramref name="reason" />, before the server answers.</summary>
    public ExpectedDeliverableView NotNeeded(string reason) => this with { State = ExpectedState.NotNeeded, Rights = default, NotNeededReason = reason };

    /// <summary>The view once it is missing again, before the server answers.</summary>
    public ExpectedDeliverableView Missing() => this with { State = ExpectedState.Missing, Rights = default, HandedOver = HandedOverView.NOTHING, NotNeededReason = string.Empty };

    /// <summary>The view once it is put back among what is needed, standing as its Deliverable in <paramref name="review" /> does, null for no review, before the server answers.</summary>
    public ExpectedDeliverableView PutBack(WorkReviewView? review) =>
        Missing() with { State = review?.Deliverables.FirstOrDefault(deliverable => deliverable.Id == DeliverableId)?.ExpectedState ?? ExpectedState.Missing };

    /// <summary>The view as <paramref name="form" />, answered from <paramref name="options" />, makes it before the server answers.</summary>
    public ExpectedDeliverableView Changed(ExpectedDeliverableFormBase form, ExpectedDeliverableOptions options) => this with
    {
        Name = form.Name.Trim(),
        Note = form.Note.Trim(),
        Kind = form.KindId == Kind?.Id ? Kind : options.Kinds.Where(kind => kind.Id == form.KindId).Select(DeliverableKindSummary.From).FirstOrDefault(),
        Approver = form.Approver == Approver?.Who ? Approver : options.Find(form.Approver),
        ApproverNow = form.Approver == Approver?.Who ? ApproverNow : options.Find(form.Approver),
    };
}
