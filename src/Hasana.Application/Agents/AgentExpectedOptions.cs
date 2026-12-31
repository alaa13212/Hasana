using Hasana.Application.Reviews;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>What the agent's person picks from for the Expected deliverables of a task: kinds and approvers for the list, none when they may not change it, and reviewers for a request for approval.</summary>
/// <param name="Reviewers">Those they may ask; an approver named on one may be asked about that one only.</param>
public sealed record AgentExpectedOptions(IReadOnlyList<AgentExpectedKind> Kinds, IReadOnlyList<AgentNamed> Approvers, IReadOnlyList<AgentNamed> ApproverTeams, IReadOnlyList<AgentNamed> Reviewers, IReadOnlyList<AgentNamed> ReviewerTeams)
{
    /// <summary>What <paramref name="writing" /> offers for the list, and <paramref name="asking" /> for a request for approval.</summary>
    public static AgentExpectedOptions From(ExpectedDeliverableOptions writing, ReviewRequestOptions asking) => new(
        writing.Kinds.Select(AgentExpectedKind.From).ToList(),
        writing.Approvers.Select(person => new AgentNamed(person.Id, person.Name)).ToList(),
        writing.Teams.Select(team => new AgentNamed(team.Id, team.Name)).ToList(),
        asking.Candidates.Concat(asking.Approvers).DistinctBy(person => person.Id).Select(person => new AgentNamed(person.Id, person.Name)).ToList(),
        asking.Teams.Select(team => new AgentNamed(team.Id, team.Name)).ToList());
}
