namespace Hasana.Application.Import;

/// <summary>An Asana team none of whose crawled projects has a Hasana team yet, which a top-level team can be made for.</summary>
public sealed record UnmatchedAsanaTeam(string Name, int Projects);
