using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>Who is to approve an Expected deliverable, as an agent reads it.</summary>
/// <param name="Id">The id of the person, team or Template role; null for the other kinds.</param>
/// <param name="Name">The name of the person, team or Template role; null for the other kinds.</param>
public sealed record AgentExpectedApprover(ExpectedApproverKind Kind, long? Id, string? Name)
{
    /// <summary>The approver as <paramref name="view" /> shows them; null for nobody.</summary>
    public static AgentExpectedApprover? From(ExpectedApproverView? view) => view is null ? null : new AgentExpectedApprover(view.Who.Kind, view.Who.Id, view.Name.Length == 0 ? null : view.Name);
}
