namespace Hasana.Application.Import;

/// <summary>How many items are stored, and how many the current round has done with and still waits for.</summary>
public readonly record struct AsanaItemCount(int Stored, int Fetched, int Waiting);
