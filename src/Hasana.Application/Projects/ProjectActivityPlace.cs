namespace Hasana.Application.Projects;

/// <summary>Where an entry stands in a project's Project activity.</summary>
/// <param name="At">When the entry's change was made.</param>
public sealed record ProjectActivityPlace(DateTimeOffset At, long EntryId);
