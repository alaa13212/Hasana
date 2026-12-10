namespace Hasana.Application.People;

/// <summary>A person as a workspace admin's list of people shows them.</summary>
public sealed record ListedPerson(long Id, string Name, string Email, bool IsWorkspaceAdmin, bool IsDeactivated);
