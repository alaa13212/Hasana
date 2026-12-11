namespace Hasana.Domain.Visibility;

/// <summary>What lets a person read beyond public projects.</summary>
/// <param name="IsWorkspaceAdmin">Whether the person is a workspace admin.</param>
/// <param name="WorkedTeamIds">The ids of the teams whose projects the person works on.</param>
public sealed record ReadReach(bool IsWorkspaceAdmin, IReadOnlyCollection<long> WorkedTeamIds);
