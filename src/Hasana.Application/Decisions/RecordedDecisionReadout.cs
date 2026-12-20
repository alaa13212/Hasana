using Hasana.Application.Attachments;

namespace Hasana.Application.Decisions;

/// <summary>What is read beside a Recorded decision for one reader to show it in full, with the newest page of its history.</summary>
/// <param name="Why">The Markdown to edit; empty unless <paramref name="CanEdit" />, whether the reader may change its project.</param>
/// <param name="ReadableTasks">The ids of the linked tasks the reader may read.</param>
public readonly record struct RecordedDecisionReadout(
    bool CanEdit,
    string Why,
    string WhyHtml,
    IReadOnlySet<long> ReadableTasks,
    IReadOnlyList<AttachmentView> Attachments,
    RecordedDecisionHistory History);
