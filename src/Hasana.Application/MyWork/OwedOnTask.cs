namespace Hasana.Application.MyWork;

/// <summary>A task, by its id and name, with the answers of one kind a person owes on it.</summary>
public readonly record struct OwedOnTask(long TaskId, string Name, OwedOfKind Owed);
