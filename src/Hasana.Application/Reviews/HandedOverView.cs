using Hasana.Application.Attachments;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What an Expected deliverable was handed over as: the link of a Deliverable, empty for none, and the attachments.</summary>
public sealed record HandedOverView(string Link, IReadOnlyList<AttachmentView> Attachments)
{
    /// <summary>Nothing to show.</summary>
    public static HandedOverView NOTHING { get; } = new(string.Empty, []);

    /// <summary>The view of <paramref name="attachment" />.</summary>
    public static HandedOverView From(AttachmentView attachment) => new(string.Empty, [attachment]);

    /// <summary>The view of what <paramref name="deliverable" /> holds: its link and the files of its latest round that has any.</summary>
    public static HandedOverView From(DeliverableView deliverable) =>
        new(deliverable.Link, deliverable.Rounds.LastOrDefault(round => round.Attachments is { Count: > 0 })?.Attachments ?? []);

    /// <summary>The view of what <paramref name="expected" /> was handed over as, whose attachment and Deliverable are loaded with whoever added each attachment.</summary>
    public static HandedOverView Of(ExpectedDeliverable expected)
    {
        if (expected.Attachment is { } attachment)
            return From(AttachmentView.From(attachment, canRemove: false));

        return expected.Deliverable is { } deliverable
            ? new HandedOverView(deliverable.Link, AttachmentView.ListOf(deliverable.Rounds.LastOrDefault(round => round.Attachments.Count > 0)?.Attachments ?? [], _ => false))
            : NOTHING;
    }
}
