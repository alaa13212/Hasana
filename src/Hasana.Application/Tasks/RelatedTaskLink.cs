namespace Hasana.Application.Tasks;

/// <summary>A link between two related tasks by its id, and whether the reader may take it off.</summary>
public readonly record struct RelatedTaskLink(long Id, bool CanRemove);
