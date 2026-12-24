namespace Hasana.Application.ActivityGrids;

/// <summary>How much finished work of one kind a day holds; <c>Kind</c> is null for private work, whose kind is not told.</summary>
public readonly record struct FinishedWorkCount(DateOnly Day, FinishedWorkKind? Kind, int Count);
