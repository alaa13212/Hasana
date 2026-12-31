using Hasana.Application.Attachments;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What an Expected deliverable was handed over as: the link of a Deliverable, empty for none, and the attachments.</summary>
public sealed record HandedOverView(string Link, IReadOnlyList<AttachmentView> Attachments)
{
    /// <summary>Nothing to show.</summary>
    public static HandedOverView NOTHING { get; } = new(string.Empty, []);

    /// <summary>The view of <paramref name="link" /> alone, empty for none.</summary>
    public static HandedOverView From(string link) => new(link, []);

    /// <summary>The view of <paramref name="attachment" />.</summary>
    public static HandedOverView From(AttachmentView attachment) => new(string.Empty, [attachment]);

    /// <summary>The view of what <paramref name="deliverable" /> has approved: its link and the files of its approved round; nothing while it is not approved.</summary>
    public static HandedOverView From(DeliverableView deliverable) => deliverable.ApprovedRound is { } round ? new HandedOverView(deliverable.Link, round.Attachments ?? []) : NOTHING;

    /// <summary>The view of what <paramref name="expected" /> was handed over as, whose attachment and Deliverable, with its reviewers and the verdicts of its rounds, are loaded with whoever added each attachment.</summary>
    public static HandedOverView Of(ExpectedDeliverable expected)
    {
        if (expected.Attachment is { } attachment)
            return From(AttachmentView.From(attachment, canRemove: false));

        return expected.Deliverable is { ApprovedRound: { } round } deliverable
            ? new HandedOverView(deliverable.Link, AttachmentView.ListOf(round.Attachments, _ => false))
            : NOTHING;
    }
}
