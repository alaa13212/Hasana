using Hasana.Application.Attachments;

namespace Hasana.Application.Decisions;

/// <summary>What is read beside a Recorded decision for one reader to show it in full, with the newest page of its history.</summary>
/// <param name="Why">The Markdown to edit; empty unless <paramref name="CanEdit" />, whether the reader may change its project.</param>
/// <param name="Tasks">The linked tasks as the reader sees them, each once, as <paramref name="Supersedes" /> holds the decisions it supersedes.</param>
public readonly record struct RecordedDecisionReadout(
    bool CanEdit,
    string Why,
    string WhyHtml,
    IReadOnlyList<RecordedDecisionTaskView> Tasks,
    IReadOnlyList<AttachmentView> Attachments,
    RecordedDecisionHistory History,
    IReadOnlyList<SupersededDecisionView> Supersedes);
