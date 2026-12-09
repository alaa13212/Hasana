namespace Hasana.Application.SignIn;

/// <summary>The person a session belongs to.</summary>
public sealed record SignedInPerson(long Id, string Name, bool IsWorkspaceAdmin);
