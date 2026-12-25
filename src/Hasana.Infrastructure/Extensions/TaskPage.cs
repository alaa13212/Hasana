using Hasana.Domain;

namespace Hasana.Infrastructure.Extensions;

/// <summary>A task a reader may read, with the project whose page shows it to them and its name; null when no readable project lists it.</summary>
internal sealed record TaskPage(long Id, string Name, long? PageProjectId, string? PageProjectName) : INamed;
