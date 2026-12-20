using Hasana.Application.Decisions;
using Hasana.Domain.Projects;

namespace Hasana.Application.Search;

/// <summary>A Recorded decision a search found, with the name of its project.</summary>
public sealed record RecordedDecisionResult(RecordedDecisionSummary Decision, string ProjectName)
{
    /// <summary>Whether the decision stands, or the mark it is shown with.</summary>
    public RecordedDecisionState State => Decision.IsWithdrawn ? RecordedDecisionState.Withdrawn : RecordedDecisionState.Standing;

    /// <summary>The result for <paramref name="decision" />, read with its project, its deciders and who withdrew it.</summary>
    public static RecordedDecisionResult From(RecordedDecision decision) => new(RecordedDecisionSummary.From(decision), decision.Project.Name);
}
