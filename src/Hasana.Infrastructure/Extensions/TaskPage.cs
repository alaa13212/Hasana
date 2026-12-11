namespace Hasana.Infrastructure.Extensions;

/// <summary>A task a reader may read, with the project whose page shows it to them; null when no readable project lists it.</summary>
internal sealed record TaskPage(long Id, string Name, long? PageProjectId);
