namespace Hasana.Application.People;

/// <summary>A person in the workspace, as a list of people to pick from shows them.</summary>
public sealed record PersonSummary(long Id, string Name, string Email);
