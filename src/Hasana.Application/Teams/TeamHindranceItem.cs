namespace Hasana.Application.Teams;

/// <summary>One of the things that keep a team from being deleted or retired, and the page it is on; <paramref name="Path" /> is null when no page shows it.</summary>
public sealed record TeamHindranceItem(string Name, string? Path);
