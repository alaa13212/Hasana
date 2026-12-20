// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

using Hasana.Application.Decisions;
using Hasana.Application.Search;

namespace Hasana.Application.Agents;

/// <summary>A Recorded decision as an agent's search finds it: its project, what was decided, the date decided and whether it stands, is superseded or is withdrawn.</summary>
public sealed record AgentRecordedDecision(long Id, long ProjectId, string ProjectName, string What, DateOnly DecidedOn, RecordedDecisionState State)
{
    /// <summary>The row for <paramref name="result" />.</summary>
    public static AgentRecordedDecision From(RecordedDecisionResult result) =>
        new(result.Decision.Id, result.Decision.ProjectId, result.ProjectName, result.Decision.What, result.Decision.DecidedOn, result.Decision.State);
}
