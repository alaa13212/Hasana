namespace Hasana.Application.Tasks;

/// <summary>The tags a task can pick from, ordered by name, and the project a new one goes to; null when the caller may add none.</summary>
public sealed record TaskTagChoices(IReadOnlyList<TagSummary> Offered, TagProject? NewTagProject);
