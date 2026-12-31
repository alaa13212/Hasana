using Hasana.Application.Extensions;
using Hasana.Application.Reviews;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A kind an agent may give an Expected deliverable, with what it carries.</summary>
/// <param name="Team">The name of the team whose kind it is.</param>
/// <param name="LinkHost">The host its links must be on; null for any.</param>
public sealed record AgentExpectedKind(long Id, string Name, string Team, DeliverableCarries Carries, string? LinkHost)
{
    /// <summary>The kind as <paramref name="view" /> offers it.</summary>
    public static AgentExpectedKind From(DeliverableKindView view) =>
        new(view.Id, DeliverableKindSummary.From(view).NameForAgent(), view.TeamName, view.Carries, view.LinkHost.Length == 0 ? null : view.LinkHost);
}
