namespace Hasana.Infrastructure.Import;

/// <summary>The items a round came across in the project with <paramref name="ProjectId" />, or, when null, in the workspace.</summary>
internal sealed record FoundItems(long? ProjectId, int Round, IReadOnlyList<FoundItem> Items);
