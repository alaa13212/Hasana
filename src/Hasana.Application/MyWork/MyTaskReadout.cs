namespace Hasana.Application.MyWork;

/// <summary>What My Tasks reads beside a task for the person with <paramref name="PersonId" />: the project whose page shows it and its name, both null when no readable one does, whether it came back to them, the reviews, decisions and Wizard round answers they owe on it and the stalled ones they have to ask somebody else for, by kind, and whom and what it waits on, both empty for none.</summary>
public sealed record MyTaskReadout(long PersonId, long? ProjectId, string? ProjectName, bool IsBack, IReadOnlyList<OwedOfKind> Owed, IReadOnlyList<WaitedOn> WaitsOn)
{
    /// <summary>Whether the person may change the task.</summary>
    public bool CanChange { get; init; }
}
