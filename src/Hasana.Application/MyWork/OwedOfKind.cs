namespace Hasana.Application.MyWork;

/// <summary>The answers of one kind a person owes on a task: how many, and the soonest date one is wanted by; null for answers with no date.</summary>
public readonly record struct OwedOfKind(OwedKind Kind, int Count, DateOnly? DueDate);
