namespace Hasana.Application.MyWork;

/// <summary>What a person owes and the date it is wanted by.</summary>
public readonly record struct OwedDate(OwedKind Kind, DateOnly Date, bool IsLate);
