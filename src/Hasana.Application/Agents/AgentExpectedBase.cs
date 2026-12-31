using Hasana.Domain.Reviews;

// ReSharper disable NotAccessedPositionalProperty.Global, UnusedAutoPropertyAccessor.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>What is asked of an Expected deliverable, on a task or in a Task template, as an agent reads it.</summary>
/// <param name="Name">What it goes by: its own name, or that of its kind.</param>
/// <param name="Carries">What its kind carries; null for one without a kind, which is handed over with nothing.</param>
public abstract record AgentExpectedBase(long Id, string Name, string? Kind, DeliverableCarries? Carries, string? Note)
{
    public long? KindId { get; init; }

    /// <summary>The host its link must be on; null for any.</summary>
    public string? LinkHost { get; init; }

    /// <summary>Who is named to approve it; null for nobody.</summary>
    public AgentExpectedApprover? Approver { get; init; }
}
