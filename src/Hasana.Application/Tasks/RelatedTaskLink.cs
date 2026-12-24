namespace Hasana.Application.Tasks;

/// <summary>A link between two related tasks by its id, whether the reader may take it off, and whether the task it leads to is late.</summary>
public readonly record struct RelatedTaskLink(long Id, bool CanRemove, bool IsLate = false);
