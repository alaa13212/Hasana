using Hasana.Application.Attachments;

namespace Hasana.Application.Decisions;

/// <summary>A Recorded decision in full; <c>Why</c> is the Markdown to edit, empty unless <c>CanEdit</c>, and <c>History</c> every change, newest first.</summary>
/// <param name="CanEdit">Whether the caller may change the project, and so edit, withdraw and reinstate it.</param>
/// <param name="LatestChangeId">The id of the newest entry of <paramref name="History" />, which an edit sends back.</param>
public sealed record RecordedDecisionView(
    RecordedDecisionSummary Summary,
    string ProjectName,
    bool CanEdit,
    string Why,
    string WhyHtml,
    IReadOnlyList<RecordedDecisionTaskView> Tasks,
    IReadOnlyList<AttachmentView> Attachments,
    IReadOnlyList<RecordedDecisionChangeView> History,
    long LatestChangeId);
