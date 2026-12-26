namespace Hasana.Application.HomePages;

/// <summary>What a line of Recent activity tells beside its latest entry: how many things it holds, and whether the reader may know the Rule that did them.</summary>
public sealed record RecentActivityReadout(int Count, bool IsRuleKnown)
{
    /// <summary>The name of the project the task is in; null for one not to be told, and for a project.</summary>
    public string? ProjectName { get; init; }

    /// <summary>The date before the Actor's first move of the day; null for what moved no date.</summary>
    public DateOnly? MovedFrom { get; init; }
}
