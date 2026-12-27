using Hasana.Application.Attachments;
using Hasana.Domain.Projects;

namespace Hasana.Application.Decisions;

/// <summary>A Recorded decision in full; <c>Why</c> is the Markdown to edit, empty unless <c>CanEdit</c>, and <c>History</c> its newest changes.</summary>
/// <param name="CanEdit">Whether the caller may change the project, and so edit, withdraw and reinstate it.</param>
/// <param name="LatestChangeId">The id of the newest entry of its history, which an edit sends back.</param>
public sealed record RecordedDecisionView(
    RecordedDecisionSummary Summary,
    string ProjectName,
    bool CanEdit,
    string Why,
    string WhyHtml,
    IReadOnlyList<RecordedDecisionTaskView> Tasks,
    IReadOnlyList<AttachmentView> Attachments,
    RecordedDecisionHistory History,
    IReadOnlyList<SupersededDecisionView> Supersedes,
    long LatestChangeId)
{
    /// <summary>The view with what <paramref name="change" /> makes of its summary.</summary>
    public RecordedDecisionView Changed(Func<RecordedDecisionSummary, RecordedDecisionSummary> change) => this with { Summary = change(Summary) };

    /// <summary>The view of <paramref name="decision" />, read with its project and as <see cref="RecordedDecisionSummary.From(RecordedDecision)" /> needs, and what <paramref name="readout" /> holds.</summary>
    public static RecordedDecisionView From(RecordedDecision decision, RecordedDecisionReadout readout) =>
        new(RecordedDecisionSummary.From(decision), decision.Project.Name, readout.CanEdit, readout.Why, readout.WhyHtml, readout.Tasks, readout.Attachments, readout.History, readout.Supersedes, readout.History.Items[0].Id);
}
