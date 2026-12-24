namespace Hasana.Application.People;

/// <summary>What a person's page reads beside a task: the project whose page shows it and its name, both null when the reader may read none that lists it, and whether the reader may change the task.</summary>
public sealed record PersonTaskReadout(long? ProjectId, string? ProjectName, bool CanChange);
