namespace Hasana.Domain.Teams;

/// <summary>A team's place in the team tree: its id and its parent's, null at the top of the tree.</summary>
public readonly record struct TeamNode(long Id, long? ParentId);
