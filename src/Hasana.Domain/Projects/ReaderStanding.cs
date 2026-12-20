namespace Hasana.Domain.Projects;

/// <summary>What, apart from their team rights, lets a person read a project.</summary>
public readonly record struct ReaderStanding(bool IsWorkspaceAdmin, bool IsMember);
