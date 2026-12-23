namespace Hasana.Application.MyWork;

/// <summary>What My Tasks reads beside a task for the person with <paramref name="PersonId" />: the project whose page shows it and its name, both null when no readable one does, whether it came back to them, and the reviews and decisions they owe on it by kind, empty for none.</summary>
public sealed record MyTaskReadout(long PersonId, long? ProjectId, string? ProjectName, bool IsBack, IReadOnlyList<OwedOfKind> Owed);
