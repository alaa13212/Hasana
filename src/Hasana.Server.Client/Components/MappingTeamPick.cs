namespace Hasana.Server.Client.Components;

/// <summary>The Hasana team with <paramref name="TeamId" /> picked for the row of the mapping with <paramref name="RowId" />.</summary>
public readonly record struct MappingTeamPick(long RowId, long TeamId);
