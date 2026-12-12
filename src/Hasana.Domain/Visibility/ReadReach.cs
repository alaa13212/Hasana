namespace Hasana.Domain.Visibility;

/// <summary>What lets a person read beyond public projects: being a workspace admin, the teams they work on and those they lead or dispatch.</summary>
public sealed record ReadReach(bool IsWorkspaceAdmin, IReadOnlyCollection<long> WorkedTeamIds, IReadOnlyCollection<long> DispatchedTeamIds);
