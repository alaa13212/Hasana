namespace Hasana.Domain.Reviews;

/// <summary>What a Deliverable or an Expected deliverable goes by: a name, or else what its built-in kind carries; neither for one with no name and no kind.</summary>
public readonly record struct ExpectedDeliverableName(string? Name, DeliverableCarries? Carries)
{
    /// <summary>What one with a name of its own, empty for none, and <paramref name="kind" /> goes by: its own name, else that of the kind.</summary>
    public static ExpectedDeliverableName Of(string own, (string Name, DeliverableCarries Carries)? kind)
    {
        string name = own.Length > 0 ? own : kind?.Name ?? string.Empty;
        return name.Length > 0 ? new ExpectedDeliverableName(name, null) : new ExpectedDeliverableName(null, kind?.Carries);
    }
}
