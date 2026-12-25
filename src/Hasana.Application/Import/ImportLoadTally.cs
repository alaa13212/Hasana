namespace Hasana.Application.Import;

/// <summary>How far a load is with one kind of what it brings in.</summary>
/// <param name="Count">How many the load brings in.</param>
/// <param name="Done">How many of those are in.</param>
public readonly record struct ImportLoadTally(int Count, int Done);
