namespace Hasana.Infrastructure.Extensions;

/// <summary>A task a reader may read, with the project whose page shows it to them and, for a subtask, the id of the task it lives under.</summary>
internal sealed record TaskPage(long Id, string Name, long OwnerProjectId, long ListedId, long? PageProjectId = null);
