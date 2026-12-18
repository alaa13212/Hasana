namespace Hasana.Infrastructure.Inbox;

/// <summary>The signer who sent a row of the Asana project mapping back and the name of its project.</summary>
internal readonly record struct MappingSentBack(long SignerId, string ProjectName);
